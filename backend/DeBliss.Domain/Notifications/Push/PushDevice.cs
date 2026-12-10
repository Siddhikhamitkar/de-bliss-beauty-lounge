using DeBliss.Domain.Common;
using DeBliss.Domain.Customers;

namespace DeBliss.Domain.Notifications.Push;

/// <summary>
/// One phone the customer app registered for push. A customer can have
/// several. Rows are deactivated, never deleted, when the customer signs out,
/// turns notifications off in the phone settings, or Expo reports the token as
/// no longer registered.
/// </summary>
public class PushDevice : AuditableEntity
{
    public Guid CustomerId { get; set; }
    public Customer? Customer { get; set; }

    /// <summary>The Expo push token, e.g. <c>ExponentPushToken[xxxx]</c>. Unique.</summary>
    public string Token { get; set; } = null!;

    /// <summary>
    /// A random id the app keeps for its install. When the token of the same
    /// install changes, the old token is deactivated instead of piling up.
    /// </summary>
    public string? InstallationId { get; set; }

    public PushPlatform Platform { get; set; }
    public string? AppVersion { get; set; }

    public bool IsActive { get; set; } = true;
    public DateTimeOffset LastRegisteredAt { get; set; }
    public DateTimeOffset? DeactivatedAt { get; set; }

    /// <summary>Why the device stopped receiving, e.g. "SignedOut", "PermissionDenied", "DeviceNotRegistered".</summary>
    public string? DeactivationReason { get; set; }
}
