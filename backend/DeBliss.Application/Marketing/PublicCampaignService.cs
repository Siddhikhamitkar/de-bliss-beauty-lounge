using DeBliss.Application.Common.Exceptions;
using DeBliss.Application.Marketing.Dtos;
using DeBliss.Application.Marketing.Ports;
using DeBliss.Application.Scheduling;
using DeBliss.Application.Scheduling.Dtos;
using DeBliss.Application.Staffing;
using DeBliss.Domain.Marketing;

namespace DeBliss.Application.Marketing;

public interface IPublicCampaignService
{
    /// <summary>The one live campaign (the active published campaign first by display order), or none.</summary>
    Task<ActiveCampaignResponse> GetActiveAsync(CancellationToken cancellationToken = default);

    /// <summary>A live campaign by id; anything not currently active is not found.</summary>
    Task<PublicCampaignDto> GetCampaignAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Any campaign rendered exactly as customers would see it, whatever its status. Admin only.</summary>
    Task<PublicCampaignDto> GetPreviewAsync(Guid id, CancellationToken cancellationToken = default);

    Task<PublicOfferResponse> GetOfferAsync(Guid offerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Genuinely bookable start times for one offer on one salon-local day:
    /// the offer's own rules first, then the existing staff availability
    /// engine for every candidate (working hours, time off, blocked time,
    /// existing appointments, service assignment, full duration fit).
    /// </summary>
    Task<OfferAvailabilityDto> GetAvailabilityAsync(Guid offerId, DateOnly date, CancellationToken cancellationToken = default);

    /// <summary>
    /// The booking gate. Must run inside the booking's serializable
    /// transaction so the quota counts cannot be overtaken by a concurrent
    /// booking. Returns the terms to snapshot and the staff member to book.
    /// </summary>
    Task<(OfferBookingTerms Terms, Guid StaffId)> AuthorizeBookingAsync(
        Guid offerId,
        Guid serviceId,
        Guid? requestedStaffId,
        DateTimeOffset start,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Customer-facing campaigns: what is live, offer details with live slot
/// counts, per-day offer availability and the booking gate. No scheduling
/// rule is duplicated: candidate times come from the offer's rules and every
/// one is answered by <see cref="IStaffAvailabilityService"/>.
/// </summary>
public sealed class PublicCampaignService(
    ICampaignRepository campaigns,
    IStaffAvailabilityService availability,
    ISalonTimeZone salonTimeZone,
    TimeProvider clock) : IPublicCampaignService
{
    public const int SlotStepMinutes = PublicAvailabilityService.SlotStepMinutes;

    public const int MaximumDaysAhead = PublicAvailabilityService.MaximumDaysAhead;

    public async Task<ActiveCampaignResponse> GetActiveAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        var live = (await campaigns.GetPublishedAsync(cancellationToken))
            .Where(campaign => campaign.StatusAt(now) == CampaignStatus.Active)
            .OrderBy(campaign => campaign.DisplayOrder)
            .ThenBy(campaign => campaign.StartsAt)
            .FirstOrDefault();

        return new ActiveCampaignResponse(
            live is null ? null : await MapCampaignAsync(live, now, cancellationToken),
            now);
    }

    public async Task<PublicCampaignDto> GetCampaignAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        var campaign = await campaigns.GetByIdAsync(id, track: false, cancellationToken);

        if (campaign is null || campaign.StatusAt(now) != CampaignStatus.Active)
        {
            throw new NotFoundException($"Campaign '{id}' was not found.");
        }

        return await MapCampaignAsync(campaign, now, cancellationToken);
    }

    public async Task<PublicCampaignDto> GetPreviewAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var campaign = await campaigns.GetByIdAsync(id, track: false, cancellationToken)
            ?? throw new NotFoundException($"Campaign '{id}' was not found.");

        return await MapCampaignAsync(campaign, clock.GetUtcNow(), cancellationToken, includePaused: true);
    }

    public async Task<PublicOfferResponse> GetOfferAsync(Guid offerId, CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        var offer = await LoadLiveOfferAsync(offerId, now, cancellationToken);
        var booked = (await campaigns.CountBookedAsync([offer.Id], cancellationToken)).GetValueOrDefault(offer.Id);

        return new PublicOfferResponse(MapOffer(offer, now, booked), offer.CampaignId, offer.Campaign.Name, now);
    }

    public async Task<OfferAvailabilityDto> GetAvailabilityAsync(
        Guid offerId,
        DateOnly date,
        CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        var zone = salonTimeZone.Zone;
        var offer = await LoadLiveOfferAsync(offerId, now, cancellationToken);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);

        if (date < today || date > today.AddDays(MaximumDaysAhead))
        {
            throw new ValidationFailedException(new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                ["date"] = [$"Choose a date between today and {MaximumDaysAhead} days ahead."]
            });
        }

        var booked = (await campaigns.CountBookedAsync([offer.Id], cancellationToken)).GetValueOrDefault(offer.Id);
        var state = OfferRules.StateAt(offer, now, booked);
        var remaining = OfferRules.Remaining(offer, booked);
        var dayStart = OfferRules.LocalMidnight(date, zone);
        var dayEnd = OfferRules.LocalMidnight(date.AddDays(1), zone);

        int? remainingToday = null;

        if (offer.MaxBookingsPerDay is { } perDay)
        {
            remainingToday = Math.Max(perDay - await campaigns.CountBookedBetweenAsync(offer.Id, dayStart, dayEnd, cancellationToken), 0);
        }

        var slots = new List<OfferSlotDto>();

        if (state == OfferRules.Available && remainingToday is not 0 && offer.Service.CanBeBooked())
        {
            var duration = offer.Service.DurationMinutes;

            foreach (var start in CandidateStarts(offer, date, dayStart, dayEnd, duration))
            {
                if (OfferRules.CheckTime(offer, start, duration, now, zone) is not null)
                {
                    continue;
                }

                var end = start.AddMinutes(duration);
                var staff = (await availability.GetAvailableStaffAsync(offer.ServiceId, start, end, cancellationToken))
                    .Where(member => OfferRules.IsStaffAllowed(offer, member.Id, start))
                    .Select(member => new OfferSlotStaffDto(member.Id, $"{member.FirstName} {member.LastName}".Trim()))
                    .ToList();

                if (staff.Count > 0)
                {
                    slots.Add(new OfferSlotDto(start, end, staff));
                }
            }
        }

        return new OfferAvailabilityDto(offer.Id, date, state, remaining, remainingToday, slots);
    }

    public async Task<(OfferBookingTerms Terms, Guid StaffId)> AuthorizeBookingAsync(
        Guid offerId,
        Guid serviceId,
        Guid? requestedStaffId,
        DateTimeOffset start,
        CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        var zone = salonTimeZone.Zone;
        var offer = await campaigns.GetOfferAsync(offerId, track: false, cancellationToken)
            ?? throw new NotFoundException($"Offer '{offerId}' was not found.");

        if (offer.ServiceId != serviceId)
        {
            throw Invalid("campaignOfferId", "This offer is for a different service.");
        }

        var campaignStatus = offer.Campaign.StatusAt(now);

        if (campaignStatus is CampaignStatus.Draft or CampaignStatus.Scheduled)
        {
            throw new NotFoundException($"Offer '{offerId}' was not found.");
        }

        var booked = (await campaigns.CountBookedAsync([offer.Id], cancellationToken)).GetValueOrDefault(offer.Id);

        switch (OfferRules.StateAt(offer, now, booked))
        {
            case OfferRules.SoldOut:
                throw new ConflictException("Sorry, this offer has just sold out.");
            case OfferRules.Expired:
                throw new ConflictException("This offer has ended.");
            case OfferRules.Paused:
                throw new ConflictException("This offer is paused at the moment.");
        }

        if (!offer.Service.CanBeBooked())
        {
            throw Invalid("serviceId", $"'{offer.Service.Name}' is not available for booking.");
        }

        var duration = offer.Service.DurationMinutes;

        if (OfferRules.CheckTime(offer, start, duration, now, zone) is { } reason)
        {
            throw Invalid("startsAt", reason);
        }

        if (offer.MaxBookingsPerDay is { } perDay)
        {
            var localDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(start, zone).DateTime);
            var onDay = await campaigns.CountBookedBetweenAsync(
                offer.Id,
                OfferRules.LocalMidnight(localDay, zone),
                OfferRules.LocalMidnight(localDay.AddDays(1), zone),
                cancellationToken);

            if (onDay >= perDay)
            {
                throw new ConflictException("This offer is fully booked on that day. Please choose another day.");
            }
        }

        Guid staffId;

        if (requestedStaffId is { } requested)
        {
            if (!OfferRules.IsStaffAllowed(offer, requested, start))
            {
                throw Invalid("staffId", "That therapist is not available for this offer.");
            }

            // Working hours, time off, conflicts and assignment are enforced by
            // the shared appointment validation that runs next.
            staffId = requested;
        }
        else
        {
            var candidates = await availability.GetAvailableStaffAsync(offer.ServiceId, start, start.AddMinutes(duration), cancellationToken);

            staffId = candidates.FirstOrDefault(member => OfferRules.IsStaffAllowed(offer, member.Id, start))?.Id
                ?? throw new ConflictException("No therapist is available at the selected time.");
        }

        return (new OfferBookingTerms(offer.Id, offer.ServiceId, offer.PromoPrice, offer.Title, offer.Terms), staffId);
    }

    private static IEnumerable<DateTimeOffset> CandidateStarts(
        CampaignOffer offer,
        DateOnly date,
        DateTimeOffset dayStart,
        DateTimeOffset dayEnd,
        int durationMinutes)
    {
        if (offer.AvailabilityMode == OfferAvailabilityMode.Manual)
        {
            return offer.ReservedSlots
                .Select(slot => slot.StartsAt)
                .Where(start => start >= dayStart && start < dayEnd)
                .Distinct()
                .Order();
        }

        var first = offer.WindowStart is { } windowStart ? dayStart.Add(windowStart.ToTimeSpan()) : dayStart;
        var last = offer.WindowEnd is { } windowEnd ? dayStart.AddMinutes(OfferRules.WindowEndMinutes(windowEnd)) : dayEnd;
        var starts = new List<DateTimeOffset>();

        // Keep the same half-hour grid as the ordinary booking page.
        var offset = (int)(first - dayStart).TotalMinutes % SlotStepMinutes;
        var slot = offset == 0 ? first : first.AddMinutes(SlotStepMinutes - offset);

        for (; slot.AddMinutes(durationMinutes) <= last; slot = slot.AddMinutes(SlotStepMinutes))
        {
            starts.Add(slot);
        }

        return starts;
    }

    private async Task<CampaignOffer> LoadLiveOfferAsync(Guid offerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var offer = await campaigns.GetOfferAsync(offerId, track: false, cancellationToken);

        if (offer is null || offer.IsPaused || offer.Campaign.StatusAt(now) != CampaignStatus.Active)
        {
            throw new NotFoundException($"Offer '{offerId}' was not found.");
        }

        return offer;
    }

    private async Task<PublicCampaignDto> MapCampaignAsync(
        Campaign campaign,
        DateTimeOffset now,
        CancellationToken cancellationToken,
        bool includePaused = false)
    {
        var offers = campaign.Offers
            .Where(offer => includePaused || !offer.IsPaused)
            .OrderBy(offer => offer.DisplayOrder)
            .ThenBy(offer => offer.Title)
            .ToList();
        var counts = await campaigns.CountBookedAsync([.. offers.Select(offer => offer.Id)], cancellationToken);

        List<PublicOfferDto> Section(OfferSection section) =>
            [.. offers
                .Where(offer => offer.Section == section)
                .Select(offer => MapOffer(offer, now, counts.GetValueOrDefault(offer.Id)))];

        return new PublicCampaignDto(
            campaign.Id,
            campaign.Name,
            campaign.Type.ToString(),
            campaign.Description,
            campaign.BannerImageUrl,
            campaign.Theme.ToString(),
            campaign.StatusAt(now).ToString(),
            campaign.StartsAt,
            campaign.EndsAt,
            campaign.ShowFlashSection,
            campaign.ShowMonthlySection,
            campaign.ShowFlashSection ? Section(OfferSection.Flash) : [],
            campaign.ShowMonthlySection ? Section(OfferSection.Monthly) : []);
    }

    internal static PublicOfferDto MapOffer(CampaignOffer offer, DateTimeOffset now, int booked)
    {
        var state = OfferRules.StateAt(offer, now, booked);

        return new PublicOfferDto(
            offer.Id,
            offer.Section.ToString(),
            offer.Title,
            offer.Description,
            offer.ImageUrl,
            offer.ServiceId,
            offer.Service.Name,
            offer.Service.ServiceCategory?.Name,
            offer.Service.DurationMinutes,
            offer.OriginalPrice,
            offer.PromoPrice,
            offer.DiscountPercent,
            offer.EffectiveValidFrom,
            offer.EffectiveValidUntil,
            offer.BookingClosesAt,
            offer.TotalSlots,
            booked,
            OfferRules.Remaining(offer, booked),
            OfferRules.DayNames(offer.EligibleDays),
            offer.WindowStart?.ToString("HH:mm"),
            offer.WindowEnd?.ToString("HH:mm"),
            [.. offer.Dates.Select(row => row.Date).Order()],
            offer.Terms,
            state,
            state == OfferRules.Available);
    }

    private static ValidationFailedException Invalid(string field, string message) =>
        new(new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [message] });
}
