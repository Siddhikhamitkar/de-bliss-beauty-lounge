using DeBliss.Application.Marketing.Ports;
using DeBliss.Domain.Marketing;
using DeBliss.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace DeBliss.Infrastructure.Persistence.Repositories;

/// <summary>
/// Campaign persistence. Every load brings the full graph the rules need:
/// offers with their service (category and assigned staff, for "can be
/// booked"), staff list, dates and reserved slots. Offer booking counts are
/// read from appointments by (offer, status) — the indexed, translatable part
/// runs in the database; DateTimeOffset filtering runs in memory because
/// SQLite cannot translate it (the same convention as the appointment
/// repository). Inside the booking's serializable transaction the count
/// query takes range locks, so two bookings for the last slot serialize.
/// </summary>
public sealed class CampaignRepository(DeBlissDbContext context) : ICampaignRepository
{
    public async Task<Campaign?> GetByIdAsync(Guid id, bool track, CancellationToken ct = default)
    {
        var query = WithGraph(context.Campaigns);

        if (!track)
        {
            query = query.AsNoTracking();
        }

        return await query.FirstOrDefaultAsync(campaign => campaign.Id == id, ct);
    }

    public async Task<IReadOnlyList<Campaign>> ListAsync(CancellationToken ct = default)
    {
        return await WithGraph(context.Campaigns).AsNoTracking().ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Campaign>> GetPublishedAsync(CancellationToken ct = default)
    {
        return await WithGraph(context.Campaigns)
            .AsNoTracking()
            .Where(campaign => campaign.PublishState == CampaignPublishState.Published
                || campaign.PublishState == CampaignPublishState.Paused)
            .ToListAsync(ct);
    }

    public async Task<CampaignOffer?> GetOfferAsync(Guid offerId, bool track, CancellationToken ct = default)
    {
        IQueryable<CampaignOffer> query = context.CampaignOffers
            .Include(offer => offer.Campaign)
            .Include(offer => offer.Service).ThenInclude(service => service.ServiceCategory)
            .Include(offer => offer.Service).ThenInclude(service => service.StaffServices).ThenInclude(link => link.Staff)
            .Include(offer => offer.Staff)
            .Include(offer => offer.Dates)
            .Include(offer => offer.ReservedSlots).ThenInclude(slot => slot.Staff)
            .AsSplitQuery();

        if (!track)
        {
            query = query.AsNoTracking();
        }

        return await query.FirstOrDefaultAsync(offer => offer.Id == offerId, ct);
    }

    public async Task<IReadOnlyDictionary<Guid, int>> CountBookedAsync(IReadOnlyCollection<Guid> offerIds, CancellationToken ct = default)
    {
        if (offerIds.Count == 0)
        {
            return new Dictionary<Guid, int>();
        }

        var rows = await HoldingSlot()
            .Where(appointment => offerIds.Contains(appointment.CampaignOfferId!.Value))
            .GroupBy(appointment => appointment.CampaignOfferId!.Value)
            .Select(group => new { OfferId = group.Key, Count = group.Count() })
            .ToListAsync(ct);

        return rows.ToDictionary(row => row.OfferId, row => row.Count);
    }

    public async Task<int> CountBookedBetweenAsync(Guid offerId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default)
    {
        var starts = await HoldingSlot()
            .Where(appointment => appointment.CampaignOfferId == offerId)
            .Select(appointment => appointment.StartsAt)
            .ToListAsync(ct);

        return starts.Count(start => start >= from && start < to);
    }

    public async Task<IReadOnlyList<OfferBookingRecord>> GetBookingsAsync(IReadOnlyCollection<Guid> offerIds, CancellationToken ct = default)
    {
        if (offerIds.Count == 0)
        {
            return [];
        }

        var rows = await context.Appointments
            .AsNoTracking()
            .Where(appointment => appointment.DeletedAt == null
                && appointment.CampaignOfferId != null
                && offerIds.Contains(appointment.CampaignOfferId.Value))
            .Select(appointment => new
            {
                OfferId = appointment.CampaignOfferId!.Value,
                appointment.Status,
                Price = appointment.OfferPriceSnapshot ?? 0m
            })
            .ToListAsync(ct);

        return [.. rows.Select(row => new OfferBookingRecord(row.OfferId, row.Status, row.Price))];
    }

    public void Add(Campaign campaign) => context.Campaigns.Add(campaign);

    public void RemoveOffer(CampaignOffer offer) => context.CampaignOffers.Remove(offer);

    /// <summary>Offer bookings that hold a slot: every status except Cancelled. A no-show used its slot.</summary>
    private IQueryable<Appointment> HoldingSlot() =>
        context.Appointments
            .AsNoTracking()
            .Where(appointment => appointment.DeletedAt == null
                && appointment.CampaignOfferId != null
                && appointment.Status != AppointmentStatus.Cancelled);

    private static IQueryable<Campaign> WithGraph(IQueryable<Campaign> campaigns) =>
        campaigns
            .Include(campaign => campaign.Offers).ThenInclude(offer => offer.Service).ThenInclude(service => service.ServiceCategory)
            .Include(campaign => campaign.Offers).ThenInclude(offer => offer.Service).ThenInclude(service => service.StaffServices).ThenInclude(link => link.Staff)
            .Include(campaign => campaign.Offers).ThenInclude(offer => offer.Staff)
            .Include(campaign => campaign.Offers).ThenInclude(offer => offer.Dates)
            .Include(campaign => campaign.Offers).ThenInclude(offer => offer.ReservedSlots).ThenInclude(slot => slot.Staff)
            .AsSplitQuery();
}
