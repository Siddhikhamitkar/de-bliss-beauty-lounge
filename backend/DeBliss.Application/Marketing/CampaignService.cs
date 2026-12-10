using System.Globalization;
using DeBliss.Application.Common.Exceptions;
using DeBliss.Application.Common.Interfaces;
using DeBliss.Application.Marketing.Dtos;
using DeBliss.Application.Marketing.Ports;
using DeBliss.Application.ServiceCatalogue.Ports;
using DeBliss.Application.Staffing.Ports;
using DeBliss.Domain.Marketing;
using DeBliss.Domain.Scheduling;

namespace DeBliss.Application.Marketing;

public interface ICampaignService
{
    Task<IReadOnlyList<CampaignSummaryDto>> ListAsync(CancellationToken cancellationToken = default);

    Task<CampaignDto> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<CampaignDto> CreateAsync(SaveCampaignRequest request, CancellationToken cancellationToken = default);

    Task<CampaignDto> UpdateAsync(Guid id, SaveCampaignRequest request, CancellationToken cancellationToken = default);

    /// <summary>Publishes now or, when the start is in the future, schedules it to go live by itself.</summary>
    Task<CampaignDto> PublishAsync(Guid id, CancellationToken cancellationToken = default);

    Task<CampaignDto> PauseAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Back to Draft: hidden from customers and editable without a live overlap check.</summary>
    Task<CampaignDto> UnpublishAsync(Guid id, CancellationToken cancellationToken = default);

    Task<CampaignDto> ArchiveAsync(Guid id, CancellationToken cancellationToken = default);

    Task<CampaignDto> AddOfferAsync(Guid campaignId, SaveCampaignOfferRequest request, CancellationToken cancellationToken = default);

    Task<CampaignDto> UpdateOfferAsync(Guid campaignId, Guid offerId, SaveCampaignOfferRequest request, CancellationToken cancellationToken = default);

    /// <summary>Removes an offer nobody has booked; a booked offer must be paused instead.</summary>
    Task<CampaignDto> RemoveOfferAsync(Guid campaignId, Guid offerId, CancellationToken cancellationToken = default);

    Task<CampaignReportDto> GetReportAsync(Guid? campaignId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Marketing &amp; campaign management for the owner. Campaigns move
/// Draft → Published (scheduled/active/expired by date) ⇄ Paused → Archived;
/// nothing is deleted except an unbooked offer. Only one campaign may be
/// published for any moment, which keeps "the primary campaign" unambiguous.
/// </summary>
public sealed class CampaignService(
    ICampaignRepository campaigns,
    IServiceRepository services,
    IStaffRepository staff,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICampaignService
{
    public async Task<IReadOnlyList<CampaignSummaryDto>> ListAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        var all = await campaigns.ListAsync(cancellationToken);
        var counts = await campaigns.CountBookedAsync([.. all.SelectMany(campaign => campaign.Offers).Select(offer => offer.Id)], cancellationToken);

        return [.. all
            .OrderBy(campaign => campaign.PublishState == CampaignPublishState.Archived)
            .ThenByDescending(campaign => campaign.StartsAt)
            .Select(campaign => new CampaignSummaryDto(
                campaign.Id,
                campaign.Name,
                campaign.Type.ToString(),
                campaign.StatusAt(now).ToString(),
                campaign.Theme.ToString(),
                campaign.StartsAt,
                campaign.EndsAt,
                campaign.DisplayOrder,
                campaign.Offers.Count(offer => offer.Section == OfferSection.Flash),
                campaign.Offers.Count(offer => offer.Section == OfferSection.Monthly),
                campaign.Offers.Sum(offer => counts.GetValueOrDefault(offer.Id))))];
    }

    public async Task<CampaignDto> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var campaign = await LoadAsync(id, track: false, cancellationToken);

        return await MapAsync(campaign, cancellationToken);
    }

    public async Task<CampaignDto> CreateAsync(SaveCampaignRequest request, CancellationToken cancellationToken = default)
    {
        var campaign = new Campaign { Id = Guid.NewGuid(), PublishState = CampaignPublishState.Draft };

        Apply(campaign, request);

        campaigns.Add(campaign);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await GetAsync(campaign.Id, cancellationToken);
    }

    public async Task<CampaignDto> UpdateAsync(Guid id, SaveCampaignRequest request, CancellationToken cancellationToken = default)
    {
        var campaign = await LoadAsync(id, track: true, cancellationToken);

        EnsureNotArchived(campaign);
        Apply(campaign, request);

        if (campaign.PublishState is CampaignPublishState.Published or CampaignPublishState.Paused)
        {
            await EnsureNoOverlapAsync(campaign, cancellationToken);
            EnsureOffersInsideCampaign(campaign);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await GetAsync(campaign.Id, cancellationToken);
    }

    public async Task<CampaignDto> PublishAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var campaign = await LoadAsync(id, track: true, cancellationToken);

        EnsureNotArchived(campaign);

        if (campaign.EndsAt <= clock.GetUtcNow())
        {
            throw Invalid("endsAt", "This campaign has already ended. Move its end date before publishing.");
        }

        if (campaign.Offers.Count == 0)
        {
            throw Invalid("offers", "Add at least one offer before publishing.");
        }

        await EnsureNoOverlapAsync(campaign, cancellationToken);
        EnsureOffersInsideCampaign(campaign);

        campaign.PublishState = CampaignPublishState.Published;
        campaign.PublishedAt ??= clock.GetUtcNow();

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await GetAsync(campaign.Id, cancellationToken);
    }

    public Task<CampaignDto> PauseAsync(Guid id, CancellationToken cancellationToken = default) =>
        TransitionAsync(id, CampaignPublishState.Paused, [CampaignPublishState.Published], "Only a published campaign can be paused.", cancellationToken);

    public Task<CampaignDto> UnpublishAsync(Guid id, CancellationToken cancellationToken = default) =>
        TransitionAsync(id, CampaignPublishState.Draft, [CampaignPublishState.Published, CampaignPublishState.Paused], "Only a published or paused campaign can be moved back to draft.", cancellationToken);

    public Task<CampaignDto> ArchiveAsync(Guid id, CancellationToken cancellationToken = default) =>
        TransitionAsync(id, CampaignPublishState.Archived, [CampaignPublishState.Draft, CampaignPublishState.Published, CampaignPublishState.Paused], "This campaign is already archived.", cancellationToken);

    public async Task<CampaignDto> AddOfferAsync(Guid campaignId, SaveCampaignOfferRequest request, CancellationToken cancellationToken = default)
    {
        var campaign = await LoadAsync(campaignId, track: true, cancellationToken);

        EnsureNotArchived(campaign);

        if (campaign.Offers.Count >= MarketingLimits.MaxOffersPerCampaign)
        {
            throw Invalid("offers", $"A campaign can hold at most {MarketingLimits.MaxOffersPerCampaign} offers.");
        }

        var offer = new CampaignOffer { CampaignId = campaign.Id, Campaign = campaign };

        await ApplyAsync(offer, request, bookedCount: 0, cancellationToken);

        campaign.Offers.Add(offer);

        if (campaign.PublishState is CampaignPublishState.Published or CampaignPublishState.Paused)
        {
            EnsureOffersInsideCampaign(campaign);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await GetAsync(campaign.Id, cancellationToken);
    }

    public async Task<CampaignDto> UpdateOfferAsync(Guid campaignId, Guid offerId, SaveCampaignOfferRequest request, CancellationToken cancellationToken = default)
    {
        var campaign = await LoadAsync(campaignId, track: true, cancellationToken);

        EnsureNotArchived(campaign);

        var offer = campaign.Offers.FirstOrDefault(candidate => candidate.Id == offerId)
            ?? throw new NotFoundException($"Offer '{offerId}' was not found in this campaign.");

        var booked = (await campaigns.CountBookedAsync([offer.Id], cancellationToken)).GetValueOrDefault(offer.Id);

        await ApplyAsync(offer, request, booked, cancellationToken);

        if (campaign.PublishState is CampaignPublishState.Published or CampaignPublishState.Paused)
        {
            EnsureOffersInsideCampaign(campaign);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await GetAsync(campaign.Id, cancellationToken);
    }

    public async Task<CampaignDto> RemoveOfferAsync(Guid campaignId, Guid offerId, CancellationToken cancellationToken = default)
    {
        var campaign = await LoadAsync(campaignId, track: true, cancellationToken);

        EnsureNotArchived(campaign);

        var offer = campaign.Offers.FirstOrDefault(candidate => candidate.Id == offerId)
            ?? throw new NotFoundException($"Offer '{offerId}' was not found in this campaign.");

        var bookings = await campaigns.GetBookingsAsync([offer.Id], cancellationToken);

        if (bookings.Count > 0)
        {
            throw new ConflictException("This offer has bookings, so it cannot be removed. Pause it instead.");
        }

        campaign.Offers.Remove(offer);
        campaigns.RemoveOffer(offer);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await GetAsync(campaign.Id, cancellationToken);
    }

    public async Task<CampaignReportDto> GetReportAsync(Guid? campaignId, CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        var source = campaignId is { } id
            ? [await LoadAsync(id, track: false, cancellationToken)]
            : await campaigns.ListAsync(cancellationToken);

        var offers = source.SelectMany(campaign => campaign.Offers).ToList();
        var bookings = await campaigns.GetBookingsAsync([.. offers.Select(offer => offer.Id)], cancellationToken);
        var byOffer = bookings.ToLookup(booking => booking.OfferId);

        var rows = offers
            .Select(offer =>
            {
                var mine = byOffer[offer.Id].ToList();
                var holding = mine.Where(booking => booking.Status != AppointmentStatus.Cancelled).ToList();
                var completed = mine.Where(booking => booking.Status == AppointmentStatus.Completed).ToList();

                return new OfferReportRowDto(
                    offer.Id,
                    offer.CampaignId,
                    offer.Campaign.Name,
                    offer.Campaign.StatusAt(now).ToString(),
                    offer.Title,
                    offer.Section.ToString(),
                    OfferRules.StateAt(offer, now, holding.Count),
                    offer.PromoPrice,
                    offer.TotalSlots,
                    holding.Count,
                    OfferRules.Remaining(offer, holding.Count),
                    completed.Count,
                    mine.Count - holding.Count,
                    holding.Where(booking => booking.Status != AppointmentStatus.NoShow).Sum(booking => booking.Price),
                    completed.Sum(booking => booking.Price));
            })
            .OrderByDescending(row => row.Booked)
            .ThenBy(row => row.OfferTitle)
            .ToList();

        return new CampaignReportDto(
            rows.Sum(row => row.Booked),
            rows.Sum(row => row.BookedRevenue),
            rows.Sum(row => row.CompletedRevenue),
            rows);
    }

    // ---- helpers ---------------------------------------------------------

    private async Task<CampaignDto> TransitionAsync(
        Guid id,
        CampaignPublishState target,
        CampaignPublishState[] allowedFrom,
        string refusal,
        CancellationToken cancellationToken)
    {
        var campaign = await LoadAsync(id, track: true, cancellationToken);

        if (!allowedFrom.Contains(campaign.PublishState))
        {
            throw new ConflictException(refusal);
        }

        campaign.PublishState = target;

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await GetAsync(campaign.Id, cancellationToken);
    }

    private async Task<Campaign> LoadAsync(Guid id, bool track, CancellationToken cancellationToken) =>
        await campaigns.GetByIdAsync(id, track, cancellationToken)
            ?? throw new NotFoundException($"Campaign '{id}' was not found.");

    private static void EnsureNotArchived(Campaign campaign)
    {
        if (campaign.PublishState == CampaignPublishState.Archived)
        {
            throw new ConflictException("An archived campaign is kept for history and cannot be changed.");
        }
    }

    private async Task EnsureNoOverlapAsync(Campaign campaign, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var clash = (await campaigns.GetPublishedAsync(cancellationToken))
            .Where(other => other.Id != campaign.Id && other.EndsAt > now)
            .FirstOrDefault(other => other.StartsAt < campaign.EndsAt && campaign.StartsAt < other.EndsAt);

        if (clash is not null)
        {
            throw new ConflictException(
                $"'{clash.Name}' is already published for part of these dates. Only one campaign can be live at a time — change the dates or move it back to draft first.");
        }
    }

    private static void EnsureOffersInsideCampaign(Campaign campaign)
    {
        var outside = campaign.Offers.FirstOrDefault(offer =>
            offer.ValidFrom is { } from && from >= campaign.EndsAt
            || offer.ValidUntil is { } until && until <= campaign.StartsAt);

        if (outside is not null)
        {
            throw Invalid("offers", $"'{outside.Title}' has validity dates entirely outside the campaign.");
        }
    }

    private static void Apply(Campaign campaign, SaveCampaignRequest request)
    {
        var errors = new ValidationErrorBuilder();

        var name = request.Name?.Trim() ?? string.Empty;
        Text(errors, "name", name, MarketingLimits.NameMaxLength, required: true);
        var description = Optional(errors, "description", request.Description, MarketingLimits.DescriptionMaxLength);
        var banner = Url(errors, "bannerImageUrl", request.BannerImageUrl);
        var type = ParseEnum<CampaignType>(errors, "type", request.Type, "Choose Flash, Monthly or Seasonal.");
        var theme = request.Theme is null
            ? CampaignTheme.Signature
            : ParseEnum<CampaignTheme>(errors, "theme", request.Theme, "Choose one of the available themes.");

        if (request.StartsAt is null)
        {
            errors.Add("startsAt", "Choose a start date.");
        }

        if (request.EndsAt is null)
        {
            errors.Add("endsAt", "Choose an end date.");
        }
        else if (request.StartsAt is { } start && request.EndsAt <= start)
        {
            errors.Add("endsAt", "The end must be after the start.");
        }

        errors.ThrowIfInvalid();

        campaign.Name = name;
        campaign.Type = type;
        campaign.Description = description;
        campaign.BannerImageUrl = banner;
        campaign.StartsAt = request.StartsAt!.Value;
        campaign.EndsAt = request.EndsAt!.Value;
        campaign.Theme = theme;
        campaign.ShowFlashSection = request.ShowFlashSection ?? true;
        campaign.ShowMonthlySection = request.ShowMonthlySection ?? true;
        campaign.DisplayOrder = request.DisplayOrder ?? 0;
    }

    private async Task ApplyAsync(CampaignOffer offer, SaveCampaignOfferRequest request, int bookedCount, CancellationToken cancellationToken)
    {
        var errors = new ValidationErrorBuilder();

        var section = ParseEnum<OfferSection>(errors, "section", request.Section, "Choose Flash or Monthly.");
        var title = request.Title?.Trim() ?? string.Empty;
        Text(errors, "title", title, MarketingLimits.NameMaxLength, required: true);
        var description = Optional(errors, "description", request.Description, MarketingLimits.DescriptionMaxLength);
        var terms = Optional(errors, "terms", request.Terms, MarketingLimits.TermsMaxLength);
        var image = Url(errors, "imageUrl", request.ImageUrl);
        var mode = request.AvailabilityMode is null
            ? OfferAvailabilityMode.Automatic
            : ParseEnum<OfferAvailabilityMode>(errors, "availabilityMode", request.AvailabilityMode, "Choose Automatic or Manual.");

        if (request.PromoPrice is not { } promo || promo < 0m)
        {
            errors.Add("promoPrice", "Enter the offer price.");
        }
        else if (request.OriginalPrice is { } original && original <= promo)
        {
            errors.Add("originalPrice", "The original price must be higher than the offer price.");
        }

        if (request.OriginalPrice is < 0m)
        {
            errors.Add("originalPrice", "The original price cannot be negative.");
        }

        if (request.ValidFrom is { } from && request.ValidUntil is { } until && until <= from)
        {
            errors.Add("validUntil", "The offer must end after it starts.");
        }

        if (request.TotalSlots is { } total && (total < 1 || total > MarketingLimits.MaxSlots))
        {
            errors.Add("totalSlots", $"Total slots must be between 1 and {MarketingLimits.MaxSlots}.");
        }
        else if (request.TotalSlots is { } lowered && lowered < bookedCount)
        {
            errors.Add("totalSlots", $"{bookedCount} slots are already booked; total slots cannot be lower than that.");
        }

        if (section == OfferSection.Flash && request.TotalSlots is null)
        {
            errors.Add("totalSlots", "A flash offer needs a number of slots.");
        }

        if (request.MaxBookingsPerDay is { } perDay && (perDay < 1 || perDay > MarketingLimits.MaxSlots))
        {
            errors.Add("maxBookingsPerDay", "Bookings per day must be at least 1.");
        }

        var notice = request.MinimumNoticeMinutes ?? 0;

        if (notice < 0 || notice > MarketingLimits.MaxNoticeMinutes)
        {
            errors.Add("minimumNoticeMinutes", "Minimum notice must be between 0 and 30 days.");
        }

        var days = OfferWeekdays.None;

        if (request.EligibleDays is null || request.EligibleDays.Count == 0)
        {
            days = OfferWeekdays.All;
        }
        else
        {
            foreach (var name in request.EligibleDays)
            {
                if (Enum.TryParse<DayOfWeek>(name?.Trim(), ignoreCase: true, out var day) && Enum.IsDefined(day))
                {
                    days |= (OfferWeekdays)(1 << (int)day);
                }
                else
                {
                    errors.Add("eligibleDays", $"'{name}' is not a day of the week.");
                }
            }
        }

        var windowStart = ParseTime(errors, "windowStart", request.WindowStart);
        var windowEnd = ParseTime(errors, "windowEnd", request.WindowEnd);

        if (windowStart is { } ws && windowEnd is { } we && OfferRules.WindowEndMinutes(we) <= ws.ToTimeSpan().TotalMinutes)
        {
            errors.Add("windowEnd", "The end time must be after the start time.");
        }

        var dates = (request.Dates ?? []).Distinct().ToList();

        if (dates.Count > MarketingLimits.MaxDatesPerOffer)
        {
            errors.Add("dates", $"At most {MarketingLimits.MaxDatesPerOffer} specific dates.");
        }

        var reserved = (request.ReservedSlots ?? []).DistinctBy(slot => (slot.StartsAt, slot.StaffId)).ToList();

        if (reserved.Count > MarketingLimits.MaxReservedSlotsPerOffer)
        {
            errors.Add("reservedSlots", $"At most {MarketingLimits.MaxReservedSlotsPerOffer} reserved times.");
        }

        if (mode == OfferAvailabilityMode.Manual && reserved.Count == 0)
        {
            errors.Add("reservedSlots", "Add at least one reserved time for a manual offer.");
        }

        if (request.ServiceId is null || request.ServiceId == Guid.Empty)
        {
            errors.Add("serviceId", "Choose the service this offer is for.");
        }

        errors.ThrowIfInvalid();

        var service = await services.GetByIdAsync(request.ServiceId!.Value, cancellationToken)
            ?? throw new NotFoundException($"Service '{request.ServiceId}' was not found.");

        if (!service.IsActive)
        {
            throw Invalid("serviceId", $"'{service.Name}' is not active.");
        }

        if (bookedCount > 0 && offer.ServiceId != Guid.Empty && offer.ServiceId != service.Id)
        {
            throw Invalid("serviceId", "This offer already has bookings, so its service cannot change.");
        }

        var staffIds = (request.StaffIds ?? []).Concat(reserved.Where(slot => slot.StaffId is not null).Select(slot => slot.StaffId!.Value))
            .Distinct()
            .ToList();

        if (staffIds.Count > 0)
        {
            var found = await staff.GetByIdsAsync(staffIds, cancellationToken);
            var qualified = (await staff.GetActiveAssignedToServiceAsync(service.Id, cancellationToken))
                .Select(member => member.Id)
                .ToHashSet();

            foreach (var missing in staffIds.Where(id => found.All(member => member.Id != id)))
            {
                errors.Add("staffIds", $"Staff member '{missing}' was not found.");
            }

            foreach (var member in found.Where(member => !qualified.Contains(member.Id)))
            {
                errors.Add("staffIds", $"{member.FirstName} {member.LastName} is not an active therapist for '{service.Name}'.");
            }

            errors.ThrowIfInvalid();
        }

        offer.Section = section;
        offer.ServiceId = service.Id;
        offer.Title = title;
        offer.Description = description;
        offer.ImageUrl = image;
        offer.OriginalPrice = request.OriginalPrice;
        offer.PromoPrice = request.PromoPrice!.Value;
        offer.ValidFrom = request.ValidFrom;
        offer.ValidUntil = request.ValidUntil;
        offer.BookingClosesAt = request.BookingClosesAt;
        offer.TotalSlots = request.TotalSlots;
        offer.MaxBookingsPerDay = request.MaxBookingsPerDay;
        offer.EligibleDays = days;
        offer.WindowStart = windowStart;
        offer.WindowEnd = windowEnd;
        offer.MinimumNoticeMinutes = notice;
        offer.AvailabilityMode = mode;
        offer.Terms = terms;
        offer.DisplayOrder = request.DisplayOrder ?? 0;
        offer.IsPaused = request.IsPaused ?? false;

        // Replace-set, the same convention the service and staff forms use.
        var requestedStaff = (request.StaffIds ?? []).Distinct().ToList();

        foreach (var link in offer.Staff.Where(link => !requestedStaff.Contains(link.StaffId)).ToList())
        {
            offer.Staff.Remove(link);
        }

        foreach (var id in requestedStaff.Where(id => offer.Staff.All(link => link.StaffId != id)))
        {
            offer.Staff.Add(new CampaignOfferStaff { CampaignOfferId = offer.Id, StaffId = id });
        }

        foreach (var row in offer.Dates.Where(row => !dates.Contains(row.Date)).ToList())
        {
            offer.Dates.Remove(row);
        }

        foreach (var date in dates.Where(date => offer.Dates.All(row => row.Date != date)))
        {
            offer.Dates.Add(new CampaignOfferDate { CampaignOfferId = offer.Id, Date = date });
        }

        foreach (var slot in offer.ReservedSlots.Where(slot => !reserved.Any(input => input.StartsAt == slot.StartsAt && input.StaffId == slot.StaffId)).ToList())
        {
            offer.ReservedSlots.Remove(slot);
        }

        foreach (var input in reserved.Where(input => !offer.ReservedSlots.Any(slot => slot.StartsAt == input.StartsAt && slot.StaffId == input.StaffId)))
        {
            offer.ReservedSlots.Add(new CampaignOfferReservedSlot
            {
                CampaignOfferId = offer.Id,
                StartsAt = input.StartsAt,
                StaffId = input.StaffId
            });
        }
    }

    private async Task<CampaignDto> MapAsync(Campaign campaign, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var counts = await campaigns.CountBookedAsync([.. campaign.Offers.Select(offer => offer.Id)], cancellationToken);

        return new CampaignDto(
            campaign.Id,
            campaign.Name,
            campaign.Type.ToString(),
            campaign.Description,
            campaign.BannerImageUrl,
            campaign.StartsAt,
            campaign.EndsAt,
            campaign.PublishState.ToString(),
            campaign.StatusAt(now).ToString(),
            campaign.Theme.ToString(),
            campaign.ShowFlashSection,
            campaign.ShowMonthlySection,
            campaign.DisplayOrder,
            campaign.PublishedAt,
            campaign.CreatedAt,
            campaign.UpdatedAt,
            [.. campaign.Offers
                .OrderBy(offer => offer.Section)
                .ThenBy(offer => offer.DisplayOrder)
                .ThenBy(offer => offer.Title)
                .Select(offer => MapOffer(offer, now, counts.GetValueOrDefault(offer.Id)))]);
    }

    private static CampaignOfferDto MapOffer(CampaignOffer offer, DateTimeOffset now, int booked) => new(
        offer.Id,
        offer.CampaignId,
        offer.Section.ToString(),
        offer.ServiceId,
        offer.Service.Name,
        offer.Service.DurationMinutes,
        offer.Service.Price,
        offer.Title,
        offer.Description,
        offer.ImageUrl,
        offer.OriginalPrice,
        offer.PromoPrice,
        offer.DiscountPercent,
        offer.ValidFrom,
        offer.ValidUntil,
        offer.BookingClosesAt,
        offer.TotalSlots,
        offer.MaxBookingsPerDay,
        OfferRules.DayNames(offer.EligibleDays),
        offer.WindowStart?.ToString("HH:mm", CultureInfo.InvariantCulture),
        offer.WindowEnd?.ToString("HH:mm", CultureInfo.InvariantCulture),
        offer.MinimumNoticeMinutes,
        offer.AvailabilityMode.ToString(),
        offer.Terms,
        offer.DisplayOrder,
        offer.IsPaused,
        [.. offer.Staff.Select(link => link.StaffId)],
        [.. offer.Dates.Select(row => row.Date).Order()],
        [.. offer.ReservedSlots
            .OrderBy(slot => slot.StartsAt)
            .Select(slot => new ReservedSlotDto(
                slot.Id,
                slot.StartsAt,
                slot.StaffId,
                slot.Staff is null ? null : $"{slot.Staff.FirstName} {slot.Staff.LastName}".Trim()))],
        booked,
        OfferRules.Remaining(offer, booked),
        OfferRules.StateAt(offer, now, booked));

    private static void Text(ValidationErrorBuilder errors, string field, string value, int max, bool required)
    {
        if (required && value.Length == 0)
        {
            errors.Add(field, "This field is required.");
        }
        else if (value.Length > max)
        {
            errors.Add(field, $"Must be {max} characters or fewer.");
        }
    }

    private static string? Optional(ValidationErrorBuilder errors, string field, string? value, int max)
    {
        var trimmed = value?.Trim();

        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        Text(errors, field, trimmed, max, required: false);

        return trimmed;
    }

    /// <summary>Images are referenced, never uploaded here: an absolute https URL (e.g. the salon's website photo storage).</summary>
    private static string? Url(ValidationErrorBuilder errors, string field, string? value)
    {
        var trimmed = value?.Trim();

        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        if (trimmed.Length > MarketingLimits.ImageUrlMaxLength
            || !Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps)
        {
            errors.Add(field, "Enter a full image address starting with https://.");
        }

        return trimmed;
    }

    private static TEnum ParseEnum<TEnum>(ValidationErrorBuilder errors, string field, string? value, string message)
        where TEnum : struct, Enum
    {
        if (!string.IsNullOrWhiteSpace(value)
            && Enum.TryParse<TEnum>(value.Trim(), ignoreCase: true, out var parsed)
            && Enum.IsDefined(parsed)
            && !int.TryParse(value, out _))
        {
            return parsed;
        }

        errors.Add(field, message);

        return default;
    }

    private static TimeOnly? ParseTime(ValidationErrorBuilder errors, string field, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (TimeOnly.TryParseExact(value.Trim(), ["HH:mm", "HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            return time;
        }

        errors.Add(field, "Use a 24-hour time such as 10:00.");

        return null;
    }

    private static ValidationFailedException Invalid(string field, string message) =>
        new(new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [message] });
}
