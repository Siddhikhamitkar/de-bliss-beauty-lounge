using DeBliss.Domain.Common;
using DeBliss.Domain.Services;

namespace DeBliss.Domain.Marketing;

/// <summary>
/// One bookable offer inside a campaign: an existing service at a promotional
/// price, bookable only inside its own rules (weekdays, daily window, optional
/// specific dates, eligible staff, notice, cut-off, quotas). Bookings are the
/// salon's ordinary appointments carrying <c>CampaignOfferId</c>; the number
/// booked is always counted from them, never stored, so a cancellation gives
/// the slot back by itself.
/// </summary>
public class CampaignOffer : AuditableEntity
{
    public Guid CampaignId { get; set; }

    public Campaign Campaign { get; set; } = null!;

    public OfferSection Section { get; set; }

    public Guid ServiceId { get; set; }

    public Service Service { get; set; } = null!;

    public string Title { get; set; } = null!;

    public string? Description { get; set; }

    /// <summary>Absolute https URL; null falls back to the service's own photo on the customer side.</summary>
    public string? ImageUrl { get; set; }

    /// <summary>The "was" price shown struck through. Null shows no comparison.</summary>
    public decimal? OriginalPrice { get; set; }

    /// <summary>The price the customer is booked at and charged.</summary>
    public decimal PromoPrice { get; set; }

    /// <summary>First moment an appointment may start under this offer; null means the campaign start.</summary>
    public DateTimeOffset? ValidFrom { get; set; }

    /// <summary>Appointments must start before this moment; null means the campaign end.</summary>
    public DateTimeOffset? ValidUntil { get; set; }

    /// <summary>No new bookings are taken after this moment, whatever the appointment date. Null: no cut-off.</summary>
    public DateTimeOffset? BookingClosesAt { get; set; }

    /// <summary>Total bookings the offer may take. Null means unlimited (typical for monthly offers).</summary>
    public int? TotalSlots { get; set; }

    /// <summary>Bookings allowed per salon-local day. Null means no daily limit.</summary>
    public int? MaxBookingsPerDay { get; set; }

    public OfferWeekdays EligibleDays { get; set; } = OfferWeekdays.All;

    /// <summary>Earliest salon-local start time; null means the start of the working day.</summary>
    public TimeOnly? WindowStart { get; set; }

    /// <summary>Latest salon-local time the service must finish by; null means the end of the working day.</summary>
    public TimeOnly? WindowEnd { get; set; }

    /// <summary>Minimum minutes between booking and the appointment start.</summary>
    public int MinimumNoticeMinutes { get; set; }

    public OfferAvailabilityMode AvailabilityMode { get; set; }

    public string? Terms { get; set; }

    public int DisplayOrder { get; set; }

    /// <summary>Pauses this one offer without touching the campaign.</summary>
    public bool IsPaused { get; set; }

    /// <summary>Staff allowed to perform the offer. Empty means every staff member qualified for the service.</summary>
    public ICollection<CampaignOfferStaff> Staff { get; set; } = new List<CampaignOfferStaff>();

    /// <summary>When any are present, the offer is bookable on these salon-local dates only.</summary>
    public ICollection<CampaignOfferDate> Dates { get; set; } = new List<CampaignOfferDate>();

    /// <summary>Start times the owner reserved for Manual availability.</summary>
    public ICollection<CampaignOfferReservedSlot> ReservedSlots { get; set; } = new List<CampaignOfferReservedSlot>();

    /// <summary>Discount against the original price, rounded to a whole percent; null when there is no saving.</summary>
    public int? DiscountPercent =>
        OriginalPrice is { } original && original > 0m && PromoPrice < original
            ? (int)Math.Round((original - PromoPrice) / original * 100m, MidpointRounding.AwayFromZero)
            : null;

    public DateTimeOffset EffectiveValidFrom => ValidFrom is { } from && from > Campaign.StartsAt ? from : Campaign.StartsAt;

    public DateTimeOffset EffectiveValidUntil => ValidUntil is { } until && until < Campaign.EndsAt ? until : Campaign.EndsAt;

    public static bool IsDayEligible(OfferWeekdays days, DayOfWeek day) =>
        (days & (OfferWeekdays)(1 << (int)day)) != 0;
}

public class CampaignOfferStaff
{
    public Guid CampaignOfferId { get; set; }

    public CampaignOffer CampaignOffer { get; set; } = null!;

    public Guid StaffId { get; set; }

    public Staffing.Staff Staff { get; set; } = null!;
}

public class CampaignOfferDate
{
    public Guid CampaignOfferId { get; set; }

    public CampaignOffer CampaignOffer { get; set; } = null!;

    public DateOnly Date { get; set; }
}

/// <summary>A start time the owner set aside for a Manual offer, optionally for one staff member.</summary>
public class CampaignOfferReservedSlot : Entity
{
    public Guid CampaignOfferId { get; set; }

    public CampaignOffer CampaignOffer { get; set; } = null!;

    public DateTimeOffset StartsAt { get; set; }

    public Guid? StaffId { get; set; }

    public Staffing.Staff? Staff { get; set; }
}
