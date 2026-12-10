using DeBliss.Domain.Billing;
using DeBliss.Domain.Common;
using DeBliss.Domain.Customers;
using DeBliss.Domain.Identity;
using DeBliss.Domain.Services;

namespace DeBliss.Domain.Scheduling;

/// <summary>
/// A booking occupying a time range. Supports multiple services, each of which can
/// be performed by a different staff member, and may belong to no customer record
/// at all when it is a walk-in.
/// </summary>
public class Appointment : AuditableEntity, ISoftDeletable
{
    /// <summary>Null for a true walk-in where no customer record was created.</summary>
    public Guid? CustomerId { get; set; }

    public Customer? Customer { get; set; }

    /// <summary>Name captured for a walk-in when no customer record exists.</summary>
    public string? WalkInCustomerName { get; set; }

    public string? WalkInCustomerPhone { get; set; }

    public DateTimeOffset StartsAt { get; set; }

    /// <summary>
    /// Stored rather than derived so that calendar range queries can be served by
    /// a single indexed column pair.
    /// </summary>
    public DateTimeOffset EndsAt { get; set; }

    public AppointmentStatus Status { get; set; }

    public AppointmentSource Source { get; set; }

    /// <summary>Internal notes for staff. Not shown to the customer.</summary>
    public string? Notes { get; set; }

    public string? CancellationReason { get; set; }

    /// <summary>
    /// Points at the first occurrence of a recurring series. Reserved so recurring
    /// appointments can be added later without restructuring this table.
    /// </summary>
    public Guid? RecurringSeriesId { get; set; }

    public Appointment? RecurringSeries { get; set; }

    public Guid? CreatedByUserId { get; set; }

    public User? CreatedByUser { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>
    /// The bundle this booking was made as, when it is a bundle appointment.
    /// The component services still live on <see cref="Services"/> as ordered
    /// snapshot lines; this pointer records which offering they were sold as.
    /// </summary>
    public Guid? ServiceBundleId { get; set; }

    public ServiceBundle? ServiceBundle { get; set; }

    /// <summary>The bundle's price at booking time, so checkout always charges what was quoted.</summary>
    public decimal? BundlePriceSnapshot { get; set; }

    /// <summary>
    /// The campaign offer this booking was made under, when it was. The offer's
    /// service line is priced at <see cref="OfferPriceSnapshot"/>, and the title
    /// and terms the customer agreed to are kept here, so later edits to the
    /// offer never change a confirmed booking.
    /// </summary>
    public Guid? CampaignOfferId { get; set; }

    public Marketing.CampaignOffer? CampaignOffer { get; set; }

    public decimal? OfferPriceSnapshot { get; set; }

    public string? OfferTitleSnapshot { get; set; }

    public string? OfferTermsSnapshot { get; set; }

    public ICollection<AppointmentService> Services { get; set; } = new List<AppointmentService>();

    public ICollection<AppointmentStatusHistory> StatusHistory { get; set; } = new List<AppointmentStatusHistory>();

    public ICollection<Invoice> Invoices { get; set; } = new List<Invoice>();
}
