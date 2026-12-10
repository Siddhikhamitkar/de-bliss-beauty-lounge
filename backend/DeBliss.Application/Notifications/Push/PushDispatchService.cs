using DeBliss.Application.Common.Interfaces;
using DeBliss.Application.Notifications.Push.Ports;
using DeBliss.Domain.Notifications.Push;
using Microsoft.Extensions.Logging;

namespace DeBliss.Application.Notifications.Push;

public sealed record PushDispatchResult(int Notifications, int Submitted, int Failed, int ReceiptsChecked);

public interface IPushDispatchService
{
    /// <summary>Sends every notification that is due, then checks receipts for earlier sends.</summary>
    Task<PushDispatchResult> ProcessDueAsync(CancellationToken ct = default);
}

/// <summary>
/// Sends due notifications through Expo. Duplicate protection works on three
/// levels: a notification is claimed by one worker (lease, as for appointment
/// reminders); its audience is frozen into one delivery row per device, which
/// a unique index allows only once; and a batch whose outcome is unknown is
/// marked Unknown instead of being sent again. A batch Expo rejected as a
/// whole (nothing sent) is retried a limited number of times.
/// </summary>
public sealed class PushDispatchService(
    IPushRepository push,
    IExpoPushClient expo,
    IUnitOfWork unitOfWork,
    ReminderWorkerIdentity worker,
    PushOptions options,
    TimeProvider timeProvider,
    ILogger<PushDispatchService> logger) : IPushDispatchService
{
    public const int BatchSize = 100;
    public const int ReceiptBatchSize = 300;
    public static readonly TimeSpan ClaimLease = TimeSpan.FromMinutes(10);

    public async Task<PushDispatchResult> ProcessDueAsync(CancellationToken ct = default)
    {
        var now = timeProvider.GetUtcNow();
        var candidates = await push.ListDispatchCandidatesAsync(now, now - ClaimLease, ct);
        int processed = 0, submitted = 0, failed = 0;

        foreach (var candidate in candidates)
        {
            if (!await push.TryClaimAsync(candidate.Id, worker.Id, timeProvider.GetUtcNow(), candidate.ClaimedBy, ct))
            {
                continue;
            }

            var notification = await push.LoadClaimedAsync(candidate.Id, worker.Id, ct);
            if (notification is null)
            {
                continue;
            }

            processed++;
            var (sent, lost) = await SendAsync(notification, ct);
            submitted += sent;
            failed += lost;
        }

        var receipts = await CheckReceiptsAsync(ct);
        return new PushDispatchResult(processed, submitted, failed, receipts);
    }

    private async Task<(int Submitted, int Failed)> SendAsync(PushNotification notification, CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();

        if (notification.Status == PushNotificationStatus.Scheduled)
        {
            if (notification.CampaignId is { } campaignId && !await push.CampaignIsPublishedAsync(campaignId, now, ct))
            {
                Finish(notification, PushNotificationStatus.Failed, "The linked campaign was no longer published, so nothing was sent.", now);
                await unitOfWork.SaveChangesAsync(ct);
                return (0, 0);
            }

            var recipients = (await push.ResolveAudienceAsync(PushNotificationService.QueryFor(notification), now, ct))
                .Take(options.MaxAudienceDevices)
                .ToList();

            if (recipients.Count == 0)
            {
                Finish(notification, PushNotificationStatus.Failed, "No device could receive it when it was due: nobody in the audience had notifications on.", now);
                await unitOfWork.SaveChangesAsync(ct);
                return (0, 0);
            }

            push.AddDeliveries(recipients.Select(recipient => new PushDelivery
            {
                Id = Guid.NewGuid(),
                NotificationId = notification.Id,
                DeviceId = recipient.DeviceId,
                CustomerId = recipient.CustomerId,
                Status = PushDeliveryStatus.Pending,
            }));
            notification.Status = PushNotificationStatus.Sending;
            notification.SendStartedAt = now;
            notification.TargetedDevices = recipients.Count;
            await unitOfWork.SaveChangesAsync(ct);
            logger.LogInformation("Push {NotificationId}: sending to {Devices} devices.", notification.Id, recipients.Count);
        }
        else
        {
            // Taken over from a worker that stopped mid-batch: whatever it was
            // submitting may already be on phones, so it is not sent again.
            var interrupted = await push.DeliveriesInStatusAsync(notification.Id, PushDeliveryStatus.Submitting, int.MaxValue, ct);
            foreach (var delivery in interrupted)
            {
                delivery.Status = PushDeliveryStatus.Unknown;
                delivery.ErrorMessage = "Sending was interrupted; not resent to avoid a duplicate.";
            }

            await unitOfWork.SaveChangesAsync(ct);
        }

        int submitted = 0, failed = 0;
        var retryLater = false;
        while (!ct.IsCancellationRequested)
        {
            var batch = await push.DeliveriesInStatusAsync(notification.Id, PushDeliveryStatus.Pending, BatchSize, ct);
            if (batch.Count == 0)
            {
                break;
            }

            var sendable = new List<PushDelivery>();
            foreach (var delivery in batch)
            {
                if (delivery.Device is not { IsActive: true })
                {
                    delivery.Status = PushDeliveryStatus.Failed;
                    delivery.ErrorCode = "DeviceInactive";
                    delivery.ErrorMessage = "The device was turned off before sending.";
                    failed++;
                    continue;
                }

                delivery.Status = PushDeliveryStatus.Submitting;
                delivery.AttemptCount++;
                sendable.Add(delivery);
            }

            notification.ClaimedAt = timeProvider.GetUtcNow();
            await unitOfWork.SaveChangesAsync(ct);

            if (sendable.Count == 0)
            {
                continue;
            }

            var messages = sendable.Select(delivery => BuildMessage(notification, delivery, delivery.Device!.Token, isTest: false)).ToList();
            var result = await expo.SendAsync(messages, ct);
            ApplyResult(sendable, result, timeProvider.GetUtcNow(), options.MaxAttempts, retryRejected: true);
            await unitOfWork.SaveChangesAsync(ct);

            submitted += sendable.Count(delivery => delivery.Status == PushDeliveryStatus.Submitted);
            failed += sendable.Count(delivery => delivery.Status is PushDeliveryStatus.Failed or PushDeliveryStatus.Unknown);

            if (result.Outcome != ExpoSendOutcome.Tickets)
            {
                logger.LogWarning("Push {NotificationId}: Expo batch {Outcome}: {Error}", notification.Id, result.Outcome, result.Error);
            }

            if (sendable.Any(delivery => delivery.Status == PushDeliveryStatus.Pending))
            {
                retryLater = true;
                break;
            }
        }

        if (retryLater || ct.IsCancellationRequested)
        {
            notification.ClaimedBy = null;
            notification.ClaimedAt = null;
            await unitOfWork.SaveChangesAsync(CancellationToken.None);
            return (submitted, failed);
        }

        var counts = (await push.CountDeliveriesAsync([notification.Id], ct)).GetValueOrDefault(notification.Id);
        var status = PushRules.FinalStatus(
            (counts?.Submitted ?? 0) + (counts?.Confirmed ?? 0),
            (counts?.Failed ?? 0) + (counts?.Unknown ?? 0));
        Finish(notification, status, status == PushNotificationStatus.Failed ? "No device accepted it. See the failed deliveries." : null, timeProvider.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        logger.LogInformation("Push {NotificationId}: finished {Status} ({Submitted} submitted, {Failed} failed).", notification.Id, status, submitted, failed);

        return (submitted, failed);
    }

    private async Task<int> CheckReceiptsAsync(CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        var waiting = await push.AwaitingReceiptAsync(now - options.ReceiptDelay, ReceiptBatchSize, ct);
        if (waiting.Count == 0)
        {
            return 0;
        }

        IReadOnlyDictionary<string, ExpoReceipt> receipts;
        try
        {
            receipts = await expo.GetReceiptsAsync(waiting.Select(delivery => delivery.TicketId!).ToList(), ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Expo receipts could not be fetched; they will be tried again.");
            return 0;
        }

        var touched = new HashSet<Guid>();
        foreach (var delivery in waiting)
        {
            if (receipts.TryGetValue(delivery.TicketId!, out var receipt))
            {
                delivery.ReceiptCheckedAt = now;
                if (receipt.Ok)
                {
                    delivery.Status = PushDeliveryStatus.Confirmed;
                }
                else
                {
                    MarkFailed(delivery, receipt.ErrorCode, receipt.Message, now);
                }

                touched.Add(delivery.NotificationId);
            }
            else if (delivery.SubmittedAt <= now - options.ReceiptGiveUp)
            {
                // Expo keeps receipts for about a day; stay Submitted, stop asking.
                delivery.ReceiptCheckedAt = now;
            }
        }

        await unitOfWork.SaveChangesAsync(ct);

        if (touched.Count > 0)
        {
            var counts = await push.CountDeliveriesAsync(touched, ct);
            foreach (var notification in await push.GetNotificationsAsync(touched, ct))
            {
                if (notification.Status is PushNotificationStatus.Sent or PushNotificationStatus.PartiallyFailed or PushNotificationStatus.Failed
                    && counts.TryGetValue(notification.Id, out var count))
                {
                    notification.Status = PushRules.FinalStatus(count.Submitted + count.Confirmed, count.Failed + count.Unknown);
                }
            }

            await unitOfWork.SaveChangesAsync(ct);
        }

        return receipts.Count;
    }

    private static void Finish(PushNotification notification, PushNotificationStatus status, string? reason, DateTimeOffset now)
    {
        notification.Status = status;
        notification.FailureReason = reason;
        notification.CompletedAt = now;
        notification.SendStartedAt ??= now;
        notification.ClaimedBy = null;
        notification.ClaimedAt = null;
    }

    /// <summary>The Expo message for one device. The data carries only the link path and ids, never customer data.</summary>
    public static ExpoPushMessage BuildMessage(PushNotification notification, PushDelivery delivery, string token, bool isTest)
    {
        var data = new Dictionary<string, string>
        {
            ["url"] = PushRules.LinkPath(notification.LinkTarget, notification.LinkTargetId),
            ["notificationId"] = notification.Id.ToString(),
            ["deliveryId"] = delivery.Id.ToString(),
        };

        return new ExpoPushMessage(
            token,
            isTest ? $"[Test] {notification.Title}" : notification.Title,
            notification.Message,
            data,
            notification.ImageUrl,
            PushRules.ChannelFor(notification.Category));
    }

    /// <summary>Records Expo's answer on each delivery, in message order.</summary>
    public static void ApplyResult(
        IReadOnlyList<PushDelivery> deliveries,
        ExpoSendResult result,
        DateTimeOffset now,
        int maxAttempts,
        bool retryRejected)
    {
        for (var index = 0; index < deliveries.Count; index++)
        {
            var delivery = deliveries[index];
            switch (result.Outcome)
            {
                case ExpoSendOutcome.Tickets when index < result.Tickets.Count:
                    var ticket = result.Tickets[index];
                    if (ticket.Ok)
                    {
                        delivery.Status = PushDeliveryStatus.Submitted;
                        delivery.TicketId = ticket.Id;
                        delivery.SubmittedAt = now;
                        delivery.ErrorCode = null;
                        delivery.ErrorMessage = null;
                    }
                    else
                    {
                        MarkFailed(delivery, ticket.ErrorCode, ticket.Message, now);
                    }

                    break;

                case ExpoSendOutcome.Rejected when retryRejected && delivery.AttemptCount < maxAttempts:
                    delivery.Status = PushDeliveryStatus.Pending;
                    delivery.ErrorMessage = Trim(result.Error);
                    break;

                case ExpoSendOutcome.Rejected:
                    delivery.Status = PushDeliveryStatus.Failed;
                    delivery.ErrorCode = "ExpoRejected";
                    delivery.ErrorMessage = Trim(result.Error);
                    break;

                default:
                    delivery.Status = PushDeliveryStatus.Unknown;
                    delivery.ErrorMessage = Trim(result.Error ?? "Expo did not return a ticket for this device.");
                    break;
            }
        }
    }

    private static void MarkFailed(PushDelivery delivery, string? code, string? message, DateTimeOffset now)
    {
        delivery.Status = PushDeliveryStatus.Failed;
        delivery.ErrorCode = Trim(code ?? "Error", 60);
        delivery.ErrorMessage = Trim(message);

        // The phone uninstalled the app or revoked the token: stop sending to it.
        if (code == "DeviceNotRegistered" && delivery.Device is { IsActive: true } device)
        {
            CustomerPushService.Deactivate(device, "DeviceNotRegistered", now);
        }
    }

    private static string? Trim(string? value, int max = 500) =>
        value is null ? null : value.Length <= max ? value : value[..max];
}
