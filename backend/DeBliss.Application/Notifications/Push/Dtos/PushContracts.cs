namespace DeBliss.Application.Notifications.Push.Dtos;

// ---- Customer app ----------------------------------------------------------

/// <summary>Sent by the app after the customer granted notification permission, and again whenever the token changes.</summary>
public sealed record RegisterPushDeviceRequest(string? Token, string? Platform, string? InstallationId, string? AppVersion);

/// <summary>Sent on sign-out, or when the app finds the phone's notification permission turned off.</summary>
public sealed record UnregisterPushDeviceRequest(string? Token, string? Reason);

public sealed record PushPreferencesDto(bool Promotions, bool Appointments, bool Engagement, bool HasActiveDevice);

public sealed record UpdatePushPreferencesRequest(bool? Promotions, bool? Appointments, bool? Engagement);

/// <summary>The app reports a tap so the owner can see opens. Only the customer's own deliveries count.</summary>
public sealed record PushOpenedRequest(Guid? DeliveryId);

// ---- Admin ---------------------------------------------------------------

public sealed record SavePushNotificationRequest(
    string? Title,
    string? Message,
    string? ImageUrl,
    string? Topic,
    string? AudienceKind,
    IReadOnlyList<Guid>? AudienceCategoryIds,
    int? AudienceInactiveDays,
    string? LinkTarget,
    Guid? LinkTargetId,
    Guid? CampaignId,
    Guid? CampaignOfferId);

public sealed record PushAudienceRequest(
    string? Topic,
    string? AudienceKind,
    IReadOnlyList<Guid>? AudienceCategoryIds,
    int? AudienceInactiveDays);

public sealed record PushAudienceDto(int Customers, int Devices);

/// <summary>
/// "Send now" carries the device count the owner was shown, so a send never
/// reaches more phones than the owner confirmed.
/// </summary>
public sealed record SendPushNowRequest(int? ConfirmedDevices);

public sealed record SchedulePushRequest(DateTimeOffset? ScheduledFor);

/// <summary>A test goes only to the active devices of the customer account with this mobile number.</summary>
public sealed record TestPushRequest(string? MobileNumber);

public sealed record TestPushResultDto(int Devices, int Submitted, int Failed, IReadOnlyList<string> Errors);

public sealed record PushStatsDto(
    int Targeted,
    int Pending,
    int Submitted,
    int Confirmed,
    int Failed,
    int Unknown,
    int Opened);

public sealed record PushNotificationSummaryDto(
    Guid Id,
    string Title,
    string Topic,
    string Category,
    string Status,
    DateTimeOffset? ScheduledFor,
    DateTimeOffset? CompletedAt,
    Guid? CampaignId,
    string? CampaignName,
    PushStatsDto Stats,
    DateTimeOffset CreatedAt);

public sealed record PushNotificationDto(
    Guid Id,
    string Title,
    string Message,
    string? ImageUrl,
    string Topic,
    string Category,
    string AudienceKind,
    IReadOnlyList<Guid> AudienceCategoryIds,
    int? AudienceInactiveDays,
    string LinkTarget,
    Guid? LinkTargetId,
    string LinkPath,
    Guid? CampaignId,
    string? CampaignName,
    Guid? CampaignOfferId,
    string? CampaignOfferTitle,
    string Status,
    DateTimeOffset? ScheduledFor,
    DateTimeOffset? SendStartedAt,
    DateTimeOffset? CompletedAt,
    string? FailureReason,
    string? CreatedByName,
    DateTimeOffset CreatedAt,
    bool CanEdit,
    PushStatsDto Stats,
    /// <summary>Other notifications for the same campaign sent in the last 7 days, to avoid repeats.</summary>
    int RecentCampaignSends);

public sealed record PushDeliveryDto(
    Guid Id,
    string CustomerName,
    string Platform,
    string Status,
    bool IsTest,
    string? ErrorCode,
    string? ErrorMessage,
    DateTimeOffset? SubmittedAt,
    DateTimeOffset? OpenedAt);
