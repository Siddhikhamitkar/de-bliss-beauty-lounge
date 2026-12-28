namespace DeBliss.Application.Scheduling.Dtos;

/// <summary>
/// One bookable start time for the public day view, with the staff members who
/// can take it. Only professional identity is exposed — no contact details.
/// </summary>
public sealed record PublicStaffOptionDto(Guid StaffId, string DisplayName);

public sealed record PublicAvailabilitySlotDto(
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    IReadOnlyList<PublicStaffOptionDto> Staff);

/// <summary>
/// Every bookable slot for one service (or several back to back) on one
/// salon-local day, in salon-local wall-clock terms. For several services a
/// slot's staff are the people who can do all of them; a slot may still be
/// bookable with "any professional" when nobody can do every service.
/// </summary>
public sealed record PublicAvailabilityDto(
    Guid ServiceId,
    DateOnly Date,
    IReadOnlyList<PublicAvailabilitySlotDto> Slots,
    int DurationMinutes = 0);
