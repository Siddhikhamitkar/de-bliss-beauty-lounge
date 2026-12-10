using DeBliss.Domain.Common;
using DeBliss.Domain.Customers;

namespace DeBliss.Domain.Notifications.Push;

/// <summary>
/// The customer's own push choices. Kept apart from the customer record and
/// from the general marketing consent. A customer with no row has the
/// defaults: promotions and engagement off, appointment notices on.
/// </summary>
public class CustomerPushPreferences : AuditableEntity
{
    public Guid CustomerId { get; set; }
    public Customer? Customer { get; set; }

    public bool PromotionsEnabled { get; set; }
    public bool AppointmentsEnabled { get; set; } = true;
    public bool EngagementEnabled { get; set; }

    public bool Allows(PushCategory category) => category switch
    {
        PushCategory.Marketing => PromotionsEnabled,
        PushCategory.Appointment => AppointmentsEnabled,
        _ => EngagementEnabled
    };

    public static CustomerPushPreferences Defaults(Guid customerId) => new() { CustomerId = customerId };
}
