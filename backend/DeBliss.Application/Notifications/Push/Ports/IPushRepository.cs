using DeBliss.Domain.Notifications.Push;

namespace DeBliss.Application.Notifications.Push.Ports;

/// <summary>Who to target: the topic's category decides which preference must be on.</summary>
public sealed record PushAudienceQuery(
    PushCategory Category,
    PushAudienceKind Kind,
    IReadOnlyList<Guid> CategoryIds,
    int? InactiveDays);

public sealed record PushRecipient(Guid CustomerId, Guid DeviceId);

public sealed record PushDeliveryCounts(
    int Total,
    int Pending,
    int Submitting,
    int Submitted,
    int Confirmed,
    int Failed,
    int Unknown,
    int Opened);

public sealed record PushDeliveryRow(PushDelivery Delivery, string CustomerName, PushPlatform Platform);

public interface IPushRepository
{
    // Devices and preferences
    Task<PushDevice?> FindDeviceByTokenAsync(string token, CancellationToken ct = default);
    Task<IReadOnlyList<PushDevice>> ActiveDevicesForInstallationAsync(string installationId, CancellationToken ct = default);
    Task<IReadOnlyList<PushDevice>> ActiveDevicesForCustomerAsync(Guid customerId, CancellationToken ct = default);
    void AddDevice(PushDevice device);
    Task<CustomerPushPreferences?> GetPreferencesAsync(Guid customerId, CancellationToken ct = default);
    void AddPreferences(CustomerPushPreferences preferences);
    Task<Guid?> FindActiveCustomerIdByPhoneAsync(string normalizedPhone, CancellationToken ct = default);

    // Notifications
    void AddNotification(PushNotification notification);
    Task<PushNotification?> GetNotificationAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<PushNotification>> ListNotificationsAsync(int take, CancellationToken ct = default);
    Task<IReadOnlyDictionary<Guid, PushDeliveryCounts>> CountDeliveriesAsync(IReadOnlyCollection<Guid> notificationIds, CancellationToken ct = default);
    Task<int> CountRecentCampaignSendsAsync(Guid campaignId, Guid excludeId, DateTimeOffset since, CancellationToken ct = default);
    Task<IReadOnlyList<PushDeliveryRow>> ListDeliveriesAsync(Guid notificationId, PushDeliveryStatus? status, int take, CancellationToken ct = default);
    Task<bool> TryUnscheduleAsync(Guid id, CancellationToken ct = default);

    // Deliveries
    void AddDeliveries(IEnumerable<PushDelivery> deliveries);
    Task<PushDelivery?> GetDeliveryAsync(Guid id, CancellationToken ct = default);

    // References the owner can link to
    Task<bool> CampaignExistsAsync(Guid campaignId, CancellationToken ct = default);
    Task<bool> CampaignIsPublishedAsync(Guid campaignId, DateTimeOffset now, CancellationToken ct = default);
    Task<Guid?> CampaignOfOfferAsync(Guid offerId, CancellationToken ct = default);
    Task<int> CountServiceCategoriesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    // Audience
    Task<IReadOnlyList<PushRecipient>> ResolveAudienceAsync(PushAudienceQuery query, DateTimeOffset now, CancellationToken ct = default);

    // Dispatch
    Task<IReadOnlyList<PushNotification>> ListDispatchCandidatesAsync(DateTimeOffset now, DateTimeOffset leaseCutoff, CancellationToken ct = default);
    Task<bool> TryClaimAsync(Guid id, string workerId, DateTimeOffset claimedAt, string? expectedClaimedBy, CancellationToken ct = default);
    Task<PushNotification?> LoadClaimedAsync(Guid id, string workerId, CancellationToken ct = default);
    Task<IReadOnlyList<PushDelivery>> DeliveriesInStatusAsync(Guid notificationId, PushDeliveryStatus status, int take, CancellationToken ct = default);
    Task<IReadOnlyList<PushDelivery>> AwaitingReceiptAsync(DateTimeOffset submittedBefore, int take, CancellationToken ct = default);
    Task<IReadOnlyList<PushNotification>> GetNotificationsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);
}
