using DeBliss.Domain.Common;

namespace DeBliss.Domain.Notifications.Push;

/// <summary>
/// One notification to one device. A real send has at most one row per
/// notification and device (unique index), which is what stops duplicates.
/// Test sends are kept apart with <see cref="IsTest"/>.
/// </summary>
public class PushDelivery : AuditableEntity
{
    public Guid NotificationId { get; set; }
    public PushNotification? Notification { get; set; }

    public Guid DeviceId { get; set; }
    public PushDevice? Device { get; set; }

    public Guid CustomerId { get; set; }

    public bool IsTest { get; set; }

    public PushDeliveryStatus Status { get; set; }

    public int AttemptCount { get; set; }

    /// <summary>Expo's ticket id, used to fetch the delivery receipt.</summary>
    public string? TicketId { get; set; }

    public DateTimeOffset? SubmittedAt { get; set; }
    public DateTimeOffset? ReceiptCheckedAt { get; set; }

    /// <summary>Expo or provider error code, e.g. DeviceNotRegistered.</summary>
    public string? ErrorCode { get; set; }
    public string? ErrorMessage { get; set; }

    /// <summary>When the app reported the customer tapped it. Only known when the app reports it.</summary>
    public DateTimeOffset? OpenedAt { get; set; }
}
