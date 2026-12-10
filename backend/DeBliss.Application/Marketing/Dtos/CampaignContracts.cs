namespace DeBliss.Application.Marketing.Dtos;

// ---- Admin -------------------------------------------------------------

/// <summary>Create or edit a campaign. Strings for enums so a bad value is a 400, never a 500.</summary>
public sealed record SaveCampaignRequest(
    string? Name,
    string? Type,
    string? Description,
    string? BannerImageUrl,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt,
    string? Theme,
    bool? ShowFlashSection,
    bool? ShowMonthlySection,
    int? DisplayOrder);

public sealed record ReservedSlotInput(DateTimeOffset StartsAt, Guid? StaffId);

/// <summary>
/// Create or edit an offer. Weekdays are names ("Monday"); window times are
/// salon-local "HH:mm"; staff empty means everyone qualified for the service.
/// </summary>
public sealed record SaveCampaignOfferRequest(
    string? Section,
    Guid? ServiceId,
    string? Title,
    string? Description,
    string? ImageUrl,
    decimal? OriginalPrice,
    decimal? PromoPrice,
    DateTimeOffset? ValidFrom,
    DateTimeOffset? ValidUntil,
    DateTimeOffset? BookingClosesAt,
    int? TotalSlots,
    int? MaxBookingsPerDay,
    IReadOnlyList<string>? EligibleDays,
    string? WindowStart,
    string? WindowEnd,
    int? MinimumNoticeMinutes,
    string? AvailabilityMode,
    string? Terms,
    int? DisplayOrder,
    bool? IsPaused,
    IReadOnlyList<Guid>? StaffIds,
    IReadOnlyList<DateOnly>? Dates,
    IReadOnlyList<ReservedSlotInput>? ReservedSlots);

public sealed record ReservedSlotDto(Guid Id, DateTimeOffset StartsAt, Guid? StaffId, string? StaffName);

public sealed record CampaignOfferDto(
    Guid Id,
    Guid CampaignId,
    string Section,
    Guid ServiceId,
    string ServiceName,
    int DurationMinutes,
    decimal ServicePrice,
    string Title,
    string? Description,
    string? ImageUrl,
    decimal? OriginalPrice,
    decimal PromoPrice,
    int? DiscountPercent,
    DateTimeOffset? ValidFrom,
    DateTimeOffset? ValidUntil,
    DateTimeOffset? BookingClosesAt,
    int? TotalSlots,
    int? MaxBookingsPerDay,
    IReadOnlyList<string> EligibleDays,
    string? WindowStart,
    string? WindowEnd,
    int MinimumNoticeMinutes,
    string AvailabilityMode,
    string? Terms,
    int DisplayOrder,
    bool IsPaused,
    IReadOnlyList<Guid> StaffIds,
    IReadOnlyList<DateOnly> Dates,
    IReadOnlyList<ReservedSlotDto> ReservedSlots,
    int BookedCount,
    int? RemainingSlots,
    string State);

public sealed record CampaignDto(
    Guid Id,
    string Name,
    string Type,
    string? Description,
    string? BannerImageUrl,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string PublishState,
    string Status,
    string Theme,
    bool ShowFlashSection,
    bool ShowMonthlySection,
    int DisplayOrder,
    DateTimeOffset? PublishedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    IReadOnlyList<CampaignOfferDto> Offers);

public sealed record CampaignSummaryDto(
    Guid Id,
    string Name,
    string Type,
    string Status,
    string Theme,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    int DisplayOrder,
    int FlashOfferCount,
    int MonthlyOfferCount,
    int BookedCount);

public sealed record OfferReportRowDto(
    Guid OfferId,
    Guid CampaignId,
    string CampaignName,
    string CampaignStatus,
    string OfferTitle,
    string Section,
    string State,
    decimal PromoPrice,
    int? TotalSlots,
    int Booked,
    int? Remaining,
    int Completed,
    int Cancelled,
    decimal BookedRevenue,
    decimal CompletedRevenue);

/// <summary>Practical offer reporting: bookings, slots, revenue at the agreed offer price. Rows are most-booked first.</summary>
public sealed record CampaignReportDto(
    int TotalBookings,
    decimal TotalBookedRevenue,
    decimal TotalCompletedRevenue,
    IReadOnlyList<OfferReportRowDto> Offers);

// ---- Customer-facing ---------------------------------------------------

/// <summary>
/// One offer as the website and app render it. <see cref="State"/> is
/// Available, SoldOut, Expired or Paused; only Available offers can be booked,
/// and the server re-checks that at booking time regardless.
/// </summary>
public sealed record PublicOfferDto(
    Guid Id,
    string Section,
    string Title,
    string? Description,
    string? ImageUrl,
    Guid ServiceId,
    string ServiceName,
    string? CategoryName,
    int DurationMinutes,
    decimal? OriginalPrice,
    decimal PromoPrice,
    int? DiscountPercent,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidUntil,
    DateTimeOffset? BookingClosesAt,
    int? TotalSlots,
    int BookedSlots,
    int? RemainingSlots,
    IReadOnlyList<string> EligibleDays,
    string? WindowStart,
    string? WindowEnd,
    IReadOnlyList<DateOnly> Dates,
    string? Terms,
    string State,
    bool IsBookable);

public sealed record PublicCampaignDto(
    Guid Id,
    string Name,
    string Type,
    string? Description,
    string? BannerImageUrl,
    string Theme,
    string Status,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    bool ShowFlashSection,
    bool ShowMonthlySection,
    IReadOnlyList<PublicOfferDto> FlashOffers,
    IReadOnlyList<PublicOfferDto> MonthlyOffers);

/// <summary>The live campaign (or none) plus the server clock, so countdowns do not trust the device clock.</summary>
public sealed record ActiveCampaignResponse(PublicCampaignDto? Campaign, DateTimeOffset ServerTime);

public sealed record PublicOfferResponse(PublicOfferDto Offer, Guid CampaignId, string CampaignName, DateTimeOffset ServerTime);

public sealed record OfferSlotStaffDto(Guid StaffId, string DisplayName);

public sealed record OfferSlotDto(DateTimeOffset StartsAt, DateTimeOffset EndsAt, IReadOnlyList<OfferSlotStaffDto> Staff);

/// <summary>Bookable starts for one offer on one salon-local day, after every offer rule and the live calendar.</summary>
public sealed record OfferAvailabilityDto(
    Guid OfferId,
    DateOnly Date,
    string State,
    int? RemainingSlots,
    int? RemainingToday,
    IReadOnlyList<OfferSlotDto> Slots);
