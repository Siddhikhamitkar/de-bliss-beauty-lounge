using DeBliss.Domain.Marketing;

namespace DeBliss.Application.Marketing.Ports;

/// <summary>
/// Campaign persistence. Loads return the whole campaign graph (offers with
/// their service, staff, dates and reserved slots); GetByIdAsync and
/// GetOfferAsync(track: true) are tracked for the admin service to mutate.
/// Offer booking counts are always read from appointments — never stored.
/// </summary>
public interface ICampaignRepository
{
    Task<Campaign?> GetByIdAsync(Guid id, bool track, CancellationToken ct = default);

    Task<IReadOnlyList<Campaign>> ListAsync(CancellationToken ct = default);

    /// <summary>Published or paused campaigns, read-only with offers, for the live lookup and overlap checks.</summary>
    Task<IReadOnlyList<Campaign>> GetPublishedAsync(CancellationToken ct = default);

    Task<CampaignOffer?> GetOfferAsync(Guid offerId, bool track, CancellationToken ct = default);

    /// <summary>Bookings that hold a slot (every status except Cancelled), per offer.</summary>
    Task<IReadOnlyDictionary<Guid, int>> CountBookedAsync(IReadOnlyCollection<Guid> offerIds, CancellationToken ct = default);

    /// <summary>Slot-holding bookings for one offer starting in [from, to).</summary>
    Task<int> CountBookedBetweenAsync(Guid offerId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default);

    /// <summary>Every appointment ever made under the given offers (any status), read-only, for reporting.</summary>
    Task<IReadOnlyList<OfferBookingRecord>> GetBookingsAsync(IReadOnlyCollection<Guid> offerIds, CancellationToken ct = default);

    void Add(Campaign campaign);

    void RemoveOffer(CampaignOffer offer);
}

public sealed record OfferBookingRecord(Guid OfferId, Domain.Scheduling.AppointmentStatus Status, decimal Price);
