using DeBliss.Application.Notifications.Push;
using DeBliss.Application.Notifications.Push.Ports;
using DeBliss.Domain.Marketing;
using DeBliss.Domain.Notifications.Push;
using Microsoft.EntityFrameworkCore;

namespace DeBliss.UnitTests.Notifications.Push;

/// <summary>Sending through Expo: batching, no duplicates, retries, receipts and dead tokens.</summary>
public class PushDispatchServiceTests : IDisposable
{
    private readonly PushHarness _h = new();

    public void Dispose() => _h.Dispose();

    private async Task<PushNotification> ReloadAsync(Guid id) =>
        await _h.Context.PushNotifications.AsNoTracking().SingleAsync(notification => notification.Id == id);

    [Fact]
    public async Task A_due_notification_goes_out_once_in_batches_of_100_with_its_link()
    {
        for (var i = 0; i < 130; i++)
        {
            await _h.SubscriberAsync($"C{i}");
        }

        var id = await _h.QueueNowAsync();

        var first = await _h.Dispatcher.ProcessDueAsync();
        var second = await _h.Dispatcher.ProcessDueAsync();

        Assert.Equal(1, first.Notifications);
        Assert.Equal(130, first.Submitted);
        Assert.Equal(0, second.Notifications);
        Assert.Equal([100, 30], _h.Expo.Batches.Select(batch => batch.Count));
        Assert.Equal(130, _h.Expo.Sent.Select(message => message.To).Distinct().Count());
        Assert.All(_h.Expo.Sent, message =>
        {
            Assert.Equal("/offers", message.Data["url"]);
            Assert.Equal("offers", message.ChannelId);
        });

        var notification = await ReloadAsync(id);
        Assert.Equal(PushNotificationStatus.Sent, notification.Status);
        Assert.Equal(130, notification.TargetedDevices);
        Assert.Null(notification.ClaimedBy);
    }

    [Fact]
    public async Task A_scheduled_notification_waits_for_its_time()
    {
        await _h.SubscriberAsync("Lina");
        var draft = await _h.Notifications.CreateAsync(PushHarness.Draft(), null);
        await _h.Notifications.ScheduleAsync(draft.Id, new(_h.Clock.GetUtcNow().AddHours(2)), null);

        await _h.Dispatcher.ProcessDueAsync();
        Assert.Empty(_h.Expo.Batches);

        _h.Clock.Advance(TimeSpan.FromHours(2));
        await _h.Dispatcher.ProcessDueAsync();
        Assert.Single(_h.Expo.Batches);
    }

    [Fact]
    public async Task Preferences_are_checked_again_when_it_is_sent()
    {
        var (lina, _) = await _h.SubscriberAsync("Lina");
        await _h.SubscriberAsync("Maya");
        var id = await _h.QueueNowAsync();

        // Lina opts out after the owner pressed send, before the worker ran.
        await _h.Customers.UpdatePreferencesAsync(lina, new(false, null, null));
        await _h.Dispatcher.ProcessDueAsync();

        Assert.Single(_h.Expo.Sent);
        Assert.Equal(1, (await ReloadAsync(id)).TargetedDevices);
    }

    [Fact]
    public async Task Another_workers_live_claim_is_left_alone()
    {
        await _h.SubscriberAsync("Lina");
        var id = await _h.QueueNowAsync();
        await _h.Repository.TryClaimAsync(id, "worker-b", _h.Clock.GetUtcNow(), null);

        var result = await _h.Dispatcher.ProcessDueAsync();

        Assert.Equal(0, result.Notifications);
        Assert.Empty(_h.Expo.Batches);
    }

    [Fact]
    public async Task A_dead_token_is_switched_off_and_the_send_counts_as_partly_failed()
    {
        await _h.SubscriberAsync("Lina");
        var (_, deadToken) = await _h.SubscriberAsync("Maya");
        var id = await _h.QueueNowAsync();
        _h.Expo.Script.Enqueue(messages => ExpoSendResult.FromTickets(messages
            .Select(message => message.To == deadToken
                ? new ExpoTicket(false, null, "DeviceNotRegistered", "not registered")
                : new ExpoTicket(true, "ticket-ok", null, null))
            .ToList()));

        await _h.Dispatcher.ProcessDueAsync();

        Assert.Equal(PushNotificationStatus.PartiallyFailed, (await ReloadAsync(id)).Status);
        var device = await _h.Context.PushDevices.AsNoTracking().SingleAsync(d => d.Token == deadToken);
        Assert.False(device.IsActive);
        Assert.Equal("DeviceNotRegistered", device.DeactivationReason);
        var failed = await _h.Notifications.ListDeliveriesAsync(id, "Failed");
        Assert.Equal("DeviceNotRegistered", Assert.Single(failed).ErrorCode);
    }

    [Fact]
    public async Task A_batch_expo_rejected_is_retried_and_then_sent_once()
    {
        await _h.SubscriberAsync("Lina");
        var id = await _h.QueueNowAsync();
        _h.Expo.Script.Enqueue(_ => ExpoSendResult.Rejected("Expo answered 503."));

        await _h.Dispatcher.ProcessDueAsync();
        Assert.Equal(PushNotificationStatus.Sending, (await ReloadAsync(id)).Status);

        await _h.Dispatcher.ProcessDueAsync();

        Assert.Equal(2, _h.Expo.Batches.Count);
        Assert.Equal(PushNotificationStatus.Sent, (await ReloadAsync(id)).Status);
    }

    [Fact]
    public async Task A_batch_rejected_every_time_fails_after_the_last_attempt()
    {
        await _h.SubscriberAsync("Lina");
        var id = await _h.QueueNowAsync();
        for (var i = 0; i < 5; i++)
        {
            _h.Expo.Script.Enqueue(_ => ExpoSendResult.Rejected("Expo answered 429."));
        }

        for (var i = 0; i < 5; i++)
        {
            await _h.Dispatcher.ProcessDueAsync();
        }

        Assert.Equal(_h.Options.MaxAttempts, _h.Expo.Batches.Count);
        Assert.Equal(PushNotificationStatus.Failed, (await ReloadAsync(id)).Status);
    }

    [Fact]
    public async Task An_unanswered_batch_is_never_sent_again()
    {
        await _h.SubscriberAsync("Lina");
        var id = await _h.QueueNowAsync();
        _h.Expo.Script.Enqueue(_ => ExpoSendResult.Ambiguous("Expo did not answer in time."));

        await _h.Dispatcher.ProcessDueAsync();
        await _h.Dispatcher.ProcessDueAsync();

        Assert.Single(_h.Expo.Batches);
        Assert.Equal(PushNotificationStatus.Failed, (await ReloadAsync(id)).Status);
        Assert.Equal(PushDeliveryStatus.Unknown, (await _h.Context.PushDeliveries.AsNoTracking().SingleAsync()).Status);
    }

    [Fact]
    public async Task A_worker_that_stopped_mid_batch_is_taken_over_without_resending()
    {
        await _h.SubscriberAsync("Lina");
        var id = await _h.QueueNowAsync();

        // Simulate a crash: the batch was marked Submitting and the worker vanished.
        await _h.Repository.TryClaimAsync(id, "crashed", _h.Clock.GetUtcNow(), null);
        var notification = await _h.Repository.LoadClaimedAsync(id, "crashed");
        notification!.Status = PushNotificationStatus.Sending;
        _h.Context.PushDeliveries.Add(new PushDelivery
        {
            Id = Guid.NewGuid(),
            NotificationId = id,
            DeviceId = (await _h.Context.PushDevices.SingleAsync()).Id,
            CustomerId = (await _h.Context.PushDevices.SingleAsync()).CustomerId,
            Status = PushDeliveryStatus.Submitting,
        });
        await _h.Context.SaveChangesAsync();

        _h.Clock.Advance(PushDispatchService.ClaimLease + TimeSpan.FromMinutes(1));
        await _h.Dispatcher.ProcessDueAsync();

        Assert.Empty(_h.Expo.Batches);
        Assert.Equal(PushDeliveryStatus.Unknown, (await _h.Context.PushDeliveries.AsNoTracking().SingleAsync()).Status);
        Assert.Equal(PushNotificationStatus.Failed, (await ReloadAsync(id)).Status);
    }

    [Fact]
    public async Task Receipts_confirm_or_fail_deliveries_after_the_delay()
    {
        await _h.SubscriberAsync("Lina");
        var (_, mayaToken) = await _h.SubscriberAsync("Maya");
        var id = await _h.QueueNowAsync();
        await _h.Dispatcher.ProcessDueAsync();
        var tickets = await _h.Context.PushDeliveries.AsNoTracking().Include(d => d.Device).ToListAsync();
        foreach (var delivery in tickets)
        {
            _h.Expo.Receipts[delivery.TicketId!] = delivery.Device!.Token == mayaToken
                ? new ExpoReceipt(false, "DeviceNotRegistered", "gone")
                : new ExpoReceipt(true, null, null);
        }

        // Too early: receipts are not asked for yet.
        await _h.Dispatcher.ProcessDueAsync();
        Assert.Empty(_h.Expo.ReceiptRequests);

        _h.Clock.Advance(TimeSpan.FromMinutes(16));
        var result = await _h.Dispatcher.ProcessDueAsync();

        Assert.Equal(2, result.ReceiptsChecked);
        var dto = await _h.Notifications.GetAsync(id);
        Assert.Equal(1, dto.Stats.Confirmed);
        Assert.Equal(1, dto.Stats.Failed);
        Assert.Equal("PartiallyFailed", dto.Status);
        Assert.False((await _h.Context.PushDevices.AsNoTracking().SingleAsync(d => d.Token == mayaToken)).IsActive);
    }

    [Fact]
    public async Task A_campaign_unpublished_before_the_scheduled_time_stops_the_send()
    {
        await _h.SubscriberAsync("Lina");
        var campaign = await _h.CampaignAsync();
        var draft = await _h.Notifications.CreateAsync(PushHarness.Draft(link: "Campaign", campaignId: campaign), null);
        await _h.Notifications.ScheduleAsync(draft.Id, new(_h.Clock.GetUtcNow().AddHours(1)), null);

        var entity = await _h.Context.Campaigns.SingleAsync();
        entity.PublishState = CampaignPublishState.Paused;
        await _h.Context.SaveChangesAsync();
        _h.Clock.Advance(TimeSpan.FromHours(1));

        await _h.Dispatcher.ProcessDueAsync();

        Assert.Empty(_h.Expo.Batches);
        var notification = await ReloadAsync(draft.Id);
        Assert.Equal(PushNotificationStatus.Failed, notification.Status);
        Assert.Contains("campaign", notification.FailureReason);
    }
}
