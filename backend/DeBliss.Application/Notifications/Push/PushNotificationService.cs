using DeBliss.Application.Common.Exceptions;
using DeBliss.Application.Common.Interfaces;
using DeBliss.Application.Notifications.Push.Dtos;
using DeBliss.Application.Notifications.Push.Ports;
using DeBliss.Domain.Customers;
using DeBliss.Domain.Notifications.Push;

namespace DeBliss.Application.Notifications.Push;

public interface IPushNotificationService
{
    Task<IReadOnlyList<PushNotificationSummaryDto>> ListAsync(CancellationToken ct = default);
    Task<PushNotificationDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<PushNotificationDto> CreateAsync(SavePushNotificationRequest request, Guid? userId, CancellationToken ct = default);
    Task<PushNotificationDto> UpdateAsync(Guid id, SavePushNotificationRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
    Task<PushAudienceDto> PreviewAudienceAsync(PushAudienceRequest request, CancellationToken ct = default);
    Task<PushNotificationDto> SendNowAsync(Guid id, SendPushNowRequest request, Guid? userId, CancellationToken ct = default);
    Task<PushNotificationDto> ScheduleAsync(Guid id, SchedulePushRequest request, Guid? userId, CancellationToken ct = default);
    Task<PushNotificationDto> UnscheduleAsync(Guid id, CancellationToken ct = default);
    Task<TestPushResultDto> SendTestAsync(Guid id, TestPushRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<PushDeliveryDto>> ListDeliveriesAsync(Guid id, string? status, CancellationToken ct = default);
}

/// <summary>
/// The owner's push notifications. Nothing is ever sent as a side effect of
/// editing: only Send now and Schedule queue a notification, and the
/// background dispatcher does the sending. Bulk topics are marketing and
/// engagement; appointment notices come from bookings, not from here.
/// </summary>
public sealed class PushNotificationService(
    IPushRepository push,
    IExpoPushClient expo,
    IUnitOfWork unitOfWork,
    PushOptions options,
    TimeProvider timeProvider) : IPushNotificationService
{
    private const int MaxTestDevices = 10;
    private const int ListTake = 200;

    public async Task<IReadOnlyList<PushNotificationSummaryDto>> ListAsync(CancellationToken ct = default)
    {
        var notifications = await push.ListNotificationsAsync(ListTake, ct);
        var counts = await push.CountDeliveriesAsync(notifications.Select(n => n.Id).ToList(), ct);

        return notifications
            .Select(notification => new PushNotificationSummaryDto(
                notification.Id,
                notification.Title,
                notification.Topic.ToString(),
                notification.Category.ToString(),
                notification.Status.ToString(),
                notification.ScheduledFor,
                notification.CompletedAt,
                notification.CampaignId,
                notification.Campaign?.Name,
                Stats(notification, counts.GetValueOrDefault(notification.Id)),
                notification.CreatedAt))
            .ToList();
    }

    public async Task<PushNotificationDto> GetAsync(Guid id, CancellationToken ct = default) =>
        await MapAsync(await LoadAsync(id, ct), ct);

    public async Task<PushNotificationDto> CreateAsync(SavePushNotificationRequest request, Guid? userId, CancellationToken ct = default)
    {
        var notification = new PushNotification
        {
            Id = Guid.NewGuid(),
            Status = PushNotificationStatus.Draft,
            CreatedByUserId = userId,
        };

        await ApplyAsync(notification, request, ct);
        push.AddNotification(notification);
        await unitOfWork.SaveChangesAsync(ct);

        return await GetAsync(notification.Id, ct);
    }

    public async Task<PushNotificationDto> UpdateAsync(Guid id, SavePushNotificationRequest request, CancellationToken ct = default)
    {
        var notification = await LoadAsync(id, ct);
        EnsureDraft(notification, "Only drafts can be edited. Unschedule it first.");

        await ApplyAsync(notification, request, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var notification = await LoadAsync(id, ct);
        EnsureDraft(notification, "Only drafts can be deleted. Sent notifications stay in the history.");

        notification.DeletedAt = timeProvider.GetUtcNow();
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<PushAudienceDto> PreviewAudienceAsync(PushAudienceRequest request, CancellationToken ct = default)
    {
        var errors = new ValidationErrorBuilder();
        var topic = ParseTopic(request.Topic, errors);
        var (kind, categoryIds, days) = ParseAudience(request.AudienceKind, request.AudienceCategoryIds, request.AudienceInactiveDays, errors);
        errors.ThrowIfInvalid();

        await EnsureCategoriesExistAsync(categoryIds, ct);
        var recipients = await push.ResolveAudienceAsync(
            new PushAudienceQuery(PushTopics.CategoryOf(topic), kind, categoryIds, days),
            timeProvider.GetUtcNow(),
            ct);

        return ToAudience(recipients);
    }

    public async Task<PushNotificationDto> SendNowAsync(Guid id, SendPushNowRequest request, Guid? userId, CancellationToken ct = default)
    {
        var notification = await LoadAsync(id, ct);
        EnsureDraft(notification, "Only a draft can be sent.");
        var now = timeProvider.GetUtcNow();
        await EnsureLinkedCampaignLiveAsync(notification, now, ct);

        var audience = ToAudience(await push.ResolveAudienceAsync(QueryFor(notification), now, ct));
        var errors = new ValidationErrorBuilder();
        if (request.ConfirmedDevices is not { } confirmed || confirmed < 0)
        {
            errors.Add("confirmedDevices", "Confirm the number of devices before sending.");
        }
        else if (audience.Devices == 0)
        {
            errors.Add("audience", "No device can receive this notification: nobody in this audience has opted in on the app yet.");
        }
        else if (audience.Devices > confirmed)
        {
            errors.Add("confirmedDevices", $"The audience is now {audience.Devices} devices, more than the {confirmed} you confirmed. Check it and send again.");
        }
        else if (audience.Devices > options.MaxAudienceDevices)
        {
            errors.Add("audience", $"An audience above {options.MaxAudienceDevices} devices cannot be sent at once.");
        }

        errors.ThrowIfInvalid();

        notification.Status = PushNotificationStatus.Scheduled;
        notification.ScheduledFor = now;
        notification.SentByUserId = userId;
        await unitOfWork.SaveChangesAsync(ct);

        return await GetAsync(id, ct);
    }

    public async Task<PushNotificationDto> ScheduleAsync(Guid id, SchedulePushRequest request, Guid? userId, CancellationToken ct = default)
    {
        var notification = await LoadAsync(id, ct);
        EnsureDraft(notification, "Only a draft can be scheduled.");
        var now = timeProvider.GetUtcNow();

        var errors = new ValidationErrorBuilder();
        if (request.ScheduledFor is not { } when)
        {
            errors.Add("scheduledFor", "Choose when to send it.");
        }
        else if (when < now + PushRules.MinScheduleLead)
        {
            errors.Add("scheduledFor", "Choose a time at least 2 minutes from now, or use Send now.");
        }
        else if (when > now + PushRules.MaxScheduleAhead)
        {
            errors.Add("scheduledFor", "Notifications can be scheduled up to 90 days ahead.");
        }

        errors.ThrowIfInvalid();
        await EnsureLinkedCampaignLiveAsync(notification, request.ScheduledFor!.Value, ct);

        notification.Status = PushNotificationStatus.Scheduled;
        notification.ScheduledFor = request.ScheduledFor;
        notification.SentByUserId = userId;
        await unitOfWork.SaveChangesAsync(ct);

        return await GetAsync(id, ct);
    }

    public async Task<PushNotificationDto> UnscheduleAsync(Guid id, CancellationToken ct = default)
    {
        var notification = await LoadAsync(id, ct);

        // A single conditional UPDATE, so a worker that already picked it up wins.
        if (!await push.TryUnscheduleAsync(id, ct))
        {
            var errors = new ValidationErrorBuilder();
            errors.Add("status", "It is already sending or was not scheduled.");
            errors.ThrowIfInvalid();
        }

        // Mirror the bulk UPDATE on the tracked instance (nothing left to save).
        notification.Status = PushNotificationStatus.Draft;
        notification.ScheduledFor = null;
        await unitOfWork.SaveChangesAsync(ct);

        return await MapAsync(notification, ct);
    }

    public async Task<TestPushResultDto> SendTestAsync(Guid id, TestPushRequest request, CancellationToken ct = default)
    {
        var notification = await LoadAsync(id, ct);
        var errors = new ValidationErrorBuilder();
        var phone = MobileNumber.Normalize(request.MobileNumber);
        if (phone is null)
        {
            errors.Add("mobileNumber", "Enter the mobile number of the customer account to test on.");
        }

        errors.ThrowIfInvalid();

        var customerId = await push.FindActiveCustomerIdByPhoneAsync(phone!, ct);
        var devices = customerId is { } found
            ? (await push.ActiveDevicesForCustomerAsync(found, ct)).Where(device => device.IsActive).Take(MaxTestDevices).ToList()
            : [];

        if (devices.Count == 0)
        {
            errors.Add("mobileNumber", "No phone with notifications turned on is signed in to that account.");
            errors.ThrowIfInvalid();
        }

        var now = timeProvider.GetUtcNow();
        var deliveries = devices.Select(device => new PushDelivery
        {
            Id = Guid.NewGuid(),
            NotificationId = notification.Id,
            DeviceId = device.Id,
            Device = device,
            CustomerId = device.CustomerId,
            IsTest = true,
            Status = PushDeliveryStatus.Submitting,
            AttemptCount = 1,
        }).ToList();
        push.AddDeliveries(deliveries);
        await unitOfWork.SaveChangesAsync(ct);

        var messages = deliveries.Select(delivery => PushDispatchService.BuildMessage(notification, delivery, delivery.Device!.Token, isTest: true)).ToList();
        var result = await expo.SendAsync(messages, ct);
        PushDispatchService.ApplyResult(deliveries, result, timeProvider.GetUtcNow(), options.MaxAttempts, retryRejected: false);
        await unitOfWork.SaveChangesAsync(ct);

        return new TestPushResultDto(
            deliveries.Count,
            deliveries.Count(delivery => delivery.Status == PushDeliveryStatus.Submitted),
            deliveries.Count(delivery => delivery.Status != PushDeliveryStatus.Submitted),
            deliveries.Where(delivery => delivery.ErrorMessage is not null).Select(delivery => delivery.ErrorMessage!).Distinct().ToList());
    }

    public async Task<IReadOnlyList<PushDeliveryDto>> ListDeliveriesAsync(Guid id, string? status, CancellationToken ct = default)
    {
        await LoadAsync(id, ct);
        PushDeliveryStatus? filter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<PushDeliveryStatus>(status, ignoreCase: true, out var parsed))
            {
                var errors = new ValidationErrorBuilder();
                errors.Add("status", "Unknown delivery status.");
                errors.ThrowIfInvalid();
            }

            filter = parsed;
        }

        var rows = await push.ListDeliveriesAsync(id, filter, 500, ct);
        return rows.Select(row => new PushDeliveryDto(
            row.Delivery.Id,
            row.CustomerName,
            row.Platform.ToString(),
            row.Delivery.Status.ToString(),
            row.Delivery.IsTest,
            row.Delivery.ErrorCode,
            row.Delivery.ErrorMessage,
            row.Delivery.SubmittedAt,
            row.Delivery.OpenedAt)).ToList();
    }

    // ---- helpers -----------------------------------------------------------

    private async Task<PushNotification> LoadAsync(Guid id, CancellationToken ct) =>
        await push.GetNotificationAsync(id, ct) ?? throw new NotFoundException("Notification not found.");

    private static void EnsureDraft(PushNotification notification, string message)
    {
        if (notification.Status != PushNotificationStatus.Draft)
        {
            var errors = new ValidationErrorBuilder();
            errors.Add("status", message);
            errors.ThrowIfInvalid();
        }
    }

    internal static PushAudienceQuery QueryFor(PushNotification notification) =>
        new(notification.Category,
            notification.AudienceKind,
            PushRules.ParseIds(notification.AudienceCategoryIds),
            notification.AudienceInactiveDays);

    private static PushAudienceDto ToAudience(IReadOnlyList<PushRecipient> recipients) =>
        new(recipients.Select(recipient => recipient.CustomerId).Distinct().Count(), recipients.Count);

    private async Task EnsureLinkedCampaignLiveAsync(PushNotification notification, DateTimeOffset at, CancellationToken ct)
    {
        if (notification.CampaignId is { } campaignId && !await push.CampaignIsPublishedAsync(campaignId, at, ct))
        {
            var errors = new ValidationErrorBuilder();
            errors.Add("campaignId", "Publish the campaign first, and make sure it has not ended: customers could not open it.");
            errors.ThrowIfInvalid();
        }
    }

    private async Task EnsureCategoriesExistAsync(IReadOnlyList<Guid> categoryIds, CancellationToken ct)
    {
        if (categoryIds.Count > 0 && await push.CountServiceCategoriesAsync(categoryIds, ct) != categoryIds.Count)
        {
            var errors = new ValidationErrorBuilder();
            errors.Add("audienceCategoryIds", "One of the chosen service categories does not exist.");
            errors.ThrowIfInvalid();
        }
    }

    private static PushTopic ParseTopic(string? value, ValidationErrorBuilder errors)
    {
        if (!Enum.TryParse<PushTopic>(value, ignoreCase: true, out var topic) || !Enum.IsDefined(topic))
        {
            errors.Add("topic", "Choose what the notification is about.");
            return PushTopic.NewOffer;
        }

        if (PushTopics.CategoryOf(topic) == PushCategory.Appointment)
        {
            errors.Add("topic", "Appointment notices are sent from bookings, not as a bulk notification.");
        }

        return topic;
    }

    private static (PushAudienceKind Kind, IReadOnlyList<Guid> CategoryIds, int? Days) ParseAudience(
        string? kindValue,
        IReadOnlyList<Guid>? categoryIds,
        int? inactiveDays,
        ValidationErrorBuilder errors)
    {
        if (!Enum.TryParse<PushAudienceKind>(kindValue, ignoreCase: true, out var kind) || !Enum.IsDefined(kind))
        {
            errors.Add("audienceKind", "Choose who should receive it.");
            return (PushAudienceKind.AllOptedIn, [], null);
        }

        IReadOnlyList<Guid> ids = [];
        int? days = null;
        if (kind == PushAudienceKind.BookedCategories)
        {
            ids = (categoryIds ?? []).Where(id => id != Guid.Empty).Distinct().ToList();
            if (ids.Count == 0)
            {
                errors.Add("audienceCategoryIds", "Choose at least one service category.");
            }
            else if (ids.Count > PushRules.MaxCategoryIds)
            {
                errors.Add("audienceCategoryIds", "Too many categories.");
            }
        }
        else if (kind == PushAudienceKind.NotVisitedFor)
        {
            days = inactiveDays;
            if (days is null || days < PushRules.MinInactiveDays || days > PushRules.MaxInactiveDays)
            {
                errors.Add("audienceInactiveDays", $"Choose between {PushRules.MinInactiveDays} and {PushRules.MaxInactiveDays} days.");
            }
        }

        return (kind, ids, days);
    }

    private async Task ApplyAsync(PushNotification notification, SavePushNotificationRequest request, CancellationToken ct)
    {
        var errors = new ValidationErrorBuilder();

        var title = request.Title?.Trim() ?? string.Empty;
        if (title.Length == 0)
        {
            errors.Add("title", "Enter a title.");
        }
        else if (title.Length > PushRules.TitleMaxLength)
        {
            errors.Add("title", $"Keep the title under {PushRules.TitleMaxLength} characters so it is not cut off.");
        }

        var message = request.Message?.Trim() ?? string.Empty;
        if (message.Length == 0)
        {
            errors.Add("message", "Enter the message.");
        }
        else if (message.Length > PushRules.MessageMaxLength)
        {
            errors.Add("message", $"Keep the message under {PushRules.MessageMaxLength} characters.");
        }

        var imageUrl = string.IsNullOrWhiteSpace(request.ImageUrl) ? null : request.ImageUrl.Trim();
        if (imageUrl is not null
            && (imageUrl.Length > PushRules.ImageUrlMaxLength
                || !Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri)
                || uri.Scheme != Uri.UriSchemeHttps))
        {
            errors.Add("imageUrl", "The image must be an https link.");
        }

        var topic = ParseTopic(request.Topic, errors);
        var (kind, categoryIds, days) = ParseAudience(request.AudienceKind, request.AudienceCategoryIds, request.AudienceInactiveDays, errors);

        if (!Enum.TryParse<PushLinkTarget>(request.LinkTarget, ignoreCase: true, out var target) || !Enum.IsDefined(target))
        {
            errors.Add("linkTarget", "Choose where the notification opens.");
        }
        else if (target == PushLinkTarget.Appointment)
        {
            errors.Add("linkTarget", "A bulk notification cannot open one appointment.");
        }

        errors.ThrowIfInvalid();

        // Campaign and offer: an offer always belongs to its campaign.
        var campaignId = request.CampaignId;
        var offerId = request.CampaignOfferId;
        if (offerId is { } offer)
        {
            var offerCampaign = await push.CampaignOfOfferAsync(offer, ct);
            if (offerCampaign is null)
            {
                errors.Add("campaignOfferId", "That offer does not exist.");
            }
            else if (campaignId is not null && campaignId != offerCampaign)
            {
                errors.Add("campaignOfferId", "That offer belongs to another campaign.");
            }
            else
            {
                campaignId = offerCampaign;
            }
        }

        if (campaignId is { } campaign && offerId is null && !await push.CampaignExistsAsync(campaign, ct))
        {
            errors.Add("campaignId", "That campaign does not exist.");
        }

        var targetId = request.LinkTargetId;
        if (target == PushLinkTarget.Campaign)
        {
            targetId ??= campaignId;
            if (targetId is null || !await push.CampaignExistsAsync(targetId.Value, ct))
            {
                errors.Add("linkTargetId", "Choose the campaign to open.");
            }
        }
        else if (target == PushLinkTarget.Offer)
        {
            targetId ??= offerId;
            if (targetId is null || await push.CampaignOfOfferAsync(targetId.Value, ct) is null)
            {
                errors.Add("linkTargetId", "Choose the offer to open.");
            }
        }
        else
        {
            targetId = null;
        }

        errors.ThrowIfInvalid();
        await EnsureCategoriesExistAsync(categoryIds, ct);

        notification.Title = title;
        notification.Message = message;
        notification.ImageUrl = imageUrl;
        notification.Topic = topic;
        notification.AudienceKind = kind;
        notification.AudienceCategoryIds = PushRules.JoinIds(categoryIds);
        notification.AudienceInactiveDays = days;
        notification.LinkTarget = target;
        notification.LinkTargetId = targetId;
        notification.CampaignId = campaignId;
        notification.CampaignOfferId = offerId;
    }

    internal static PushStatsDto Stats(PushNotification notification, PushDeliveryCounts? counts)
    {
        counts ??= new PushDeliveryCounts(0, 0, 0, 0, 0, 0, 0, 0);
        return new PushStatsDto(
            Math.Max(notification.TargetedDevices, counts.Total),
            counts.Pending + counts.Submitting,
            counts.Submitted,
            counts.Confirmed,
            counts.Failed,
            counts.Unknown,
            counts.Opened);
    }

    private async Task<PushNotificationDto> MapAsync(PushNotification notification, CancellationToken ct)
    {
        var counts = await push.CountDeliveriesAsync([notification.Id], ct);
        var recent = notification.CampaignId is { } campaignId
            ? await push.CountRecentCampaignSendsAsync(campaignId, notification.Id, timeProvider.GetUtcNow().AddDays(-7), ct)
            : 0;

        return new PushNotificationDto(
            notification.Id,
            notification.Title,
            notification.Message,
            notification.ImageUrl,
            notification.Topic.ToString(),
            notification.Category.ToString(),
            notification.AudienceKind.ToString(),
            PushRules.ParseIds(notification.AudienceCategoryIds),
            notification.AudienceInactiveDays,
            notification.LinkTarget.ToString(),
            notification.LinkTargetId,
            PushRules.LinkPath(notification.LinkTarget, notification.LinkTargetId),
            notification.CampaignId,
            notification.Campaign?.Name,
            notification.CampaignOfferId,
            notification.CampaignOffer?.Title,
            notification.Status.ToString(),
            notification.ScheduledFor,
            notification.SendStartedAt,
            notification.CompletedAt,
            notification.FailureReason,
            notification.CreatedByUser is null
                ? null
                : $"{notification.CreatedByUser.FirstName} {notification.CreatedByUser.LastName}".Trim(),
            notification.CreatedAt,
            notification.Status == PushNotificationStatus.Draft,
            Stats(notification, counts.GetValueOrDefault(notification.Id)),
            recent);
    }
}
