using DeBliss.Domain.Marketing;

namespace DeBliss.Application.Marketing;

/// <summary>
/// The offer rules in one place, shared by the slot list and the booking gate
/// so a time the customer is shown is exactly a time the server will accept.
/// Pure: the caller supplies the clock, the salon zone and the live counts.
/// </summary>
public static class OfferRules
{
    public const string Available = "Available";
    public const string SoldOut = "SoldOut";
    public const string Expired = "Expired";
    public const string Paused = "Paused";
    public const string Upcoming = "Upcoming";
    public const string Draft = "Draft";

    /// <summary>The offer's state at a moment, given how many bookings hold a slot.</summary>
    public static string StateAt(CampaignOffer offer, DateTimeOffset now, int booked)
    {
        var campaignStatus = offer.Campaign.StatusAt(now);

        if (campaignStatus is CampaignStatus.Expired or CampaignStatus.Archived
            || now >= offer.EffectiveValidUntil
            || offer.BookingClosesAt is { } closes && now >= closes)
        {
            return Expired;
        }

        if (offer.IsPaused || campaignStatus == CampaignStatus.Paused)
        {
            return Paused;
        }

        if (offer.TotalSlots is { } total && booked >= total)
        {
            return SoldOut;
        }

        return campaignStatus switch
        {
            CampaignStatus.Draft => Draft,
            CampaignStatus.Scheduled => Upcoming,
            _ => Available
        };
    }

    public static int? Remaining(CampaignOffer offer, int booked) =>
        offer.TotalSlots is { } total ? Math.Max(total - booked, 0) : null;

    /// <summary>
    /// Whether one start time satisfies the offer's own time rules (validity,
    /// weekday, specific dates, daily window, notice, manual reservations).
    /// Staff availability and quotas are checked by the caller. Returns the
    /// customer-facing reason, or null when the time is allowed.
    /// </summary>
    public static string? CheckTime(
        CampaignOffer offer,
        DateTimeOffset start,
        int durationMinutes,
        DateTimeOffset now,
        TimeZoneInfo zone)
    {
        if (start < offer.EffectiveValidFrom || start >= offer.EffectiveValidUntil)
        {
            return "This time is outside the offer's validity period.";
        }

        if (start < now.AddMinutes(offer.MinimumNoticeMinutes) || start <= now)
        {
            return "This time is too soon to book under this offer.";
        }

        var localStart = TimeZoneInfo.ConvertTime(start, zone);
        var day = DateOnly.FromDateTime(localStart.DateTime);

        if (!CampaignOffer.IsDayEligible(offer.EligibleDays, localStart.DayOfWeek))
        {
            return "This offer is not available on that day of the week.";
        }

        if (offer.Dates.Count > 0 && offer.Dates.All(row => row.Date != day))
        {
            return "This offer is not available on that date.";
        }

        // Minutes from the start day's local midnight, so a treatment running
        // past midnight compares as later than any same-day window end.
        var startMinutes = localStart.TimeOfDay.TotalMinutes;
        var endMinutes = startMinutes + durationMinutes;

        if (offer.WindowStart is { } windowStart && startMinutes < windowStart.ToTimeSpan().TotalMinutes)
        {
            return "This time is outside the offer's hours.";
        }

        if (offer.WindowEnd is { } windowEnd && endMinutes > WindowEndMinutes(windowEnd))
        {
            return "The treatment would run past the offer's hours.";
        }

        if (offer.AvailabilityMode == OfferAvailabilityMode.Manual
            && offer.ReservedSlots.All(slot => slot.StartsAt != start))
        {
            return "This time is not one of the offer's reserved times.";
        }

        return null;
    }

    /// <summary>A window ending at 00:00 means midnight at the end of the day.</summary>
    public static double WindowEndMinutes(TimeOnly windowEnd) =>
        windowEnd == TimeOnly.MinValue ? 24 * 60 : windowEnd.ToTimeSpan().TotalMinutes;

    /// <summary>Staff allowed for this start: the offer's list (or everyone) narrowed by a manual reservation's staff.</summary>
    public static bool IsStaffAllowed(CampaignOffer offer, Guid staffId, DateTimeOffset start)
    {
        if (offer.Staff.Count > 0 && offer.Staff.All(link => link.StaffId != staffId))
        {
            return false;
        }

        if (offer.AvailabilityMode == OfferAvailabilityMode.Manual)
        {
            var reserved = offer.ReservedSlots.Where(slot => slot.StartsAt == start).ToList();

            return reserved.Any(slot => slot.StaffId is null || slot.StaffId == staffId);
        }

        return true;
    }

    public static IReadOnlyList<string> DayNames(OfferWeekdays days) =>
        [.. Enum.GetValues<DayOfWeek>()
            .Where(day => CampaignOffer.IsDayEligible(days, day))
            .Select(day => day.ToString())];

    /// <summary>Salon-local midnight of a date as an instant.</summary>
    public static DateTimeOffset LocalMidnight(DateOnly date, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(TimeOnly.MinValue);

        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }
}
