using DeBliss.Application.Notifications.Push.Ports;
using DeBliss.Application.Scheduling;
using DeBliss.Domain.Marketing;
using DeBliss.Domain.Notifications.Push;
using DeBliss.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace DeBliss.Infrastructure.Persistence.Repositories;

/// <summary>
/// Push persistence. As elsewhere, DateTimeOffset comparisons and ordering run
/// in memory (SQLite cannot translate them) after the translatable filters
/// narrowed the rows in the database. Claims are single conditional UPDATEs.
/// </summary>
public sealed class PushRepository(DeBlissDbContext context, ISalonTimeZone salonTimeZone) : IPushRepository
{
    // ---- devices and preferences ---------------------------------------------

    public Task<PushDevice?> FindDeviceByTokenAsync(string token, CancellationToken ct = default) =>
        context.PushDevices.FirstOrDefaultAsync(device => device.Token == token, ct);

    public async Task<IReadOnlyList<PushDevice>> ActiveDevicesForInstallationAsync(string installationId, CancellationToken ct = default) =>
        await context.PushDevices.Where(device => device.InstallationId == installationId && device.IsActive).ToListAsync(ct);

    public async Task<IReadOnlyList<PushDevice>> ActiveDevicesForCustomerAsync(Guid customerId, CancellationToken ct = default) =>
        await context.PushDevices.Where(device => device.CustomerId == customerId && device.IsActive).ToListAsync(ct);

    public void AddDevice(PushDevice device) => context.PushDevices.Add(device);

    public Task<CustomerPushPreferences?> GetPreferencesAsync(Guid customerId, CancellationToken ct = default) =>
        context.CustomerPushPreferences.FirstOrDefaultAsync(preferences => preferences.CustomerId == customerId, ct);

    public void AddPreferences(CustomerPushPreferences preferences) => context.CustomerPushPreferences.Add(preferences);

    public async Task<Guid?> FindActiveCustomerIdByPhoneAsync(string normalizedPhone, CancellationToken ct = default) =>
        await context.Customers
            .Where(customer => customer.NormalizedPhoneNumber == normalizedPhone && customer.IsActive)
            .Select(customer => (Guid?)customer.Id)
            .FirstOrDefaultAsync(ct);

    // ---- notifications -------------------------------------------------------

    public void AddNotification(PushNotification notification) => context.PushNotifications.Add(notification);

    public Task<PushNotification?> GetNotificationAsync(Guid id, CancellationToken ct = default) =>
        context.PushNotifications
            .Include(notification => notification.Campaign)
            .Include(notification => notification.CampaignOffer)
            .Include(notification => notification.CreatedByUser)
            .FirstOrDefaultAsync(notification => notification.Id == id && notification.DeletedAt == null, ct);

    public async Task<IReadOnlyList<PushNotification>> ListNotificationsAsync(int take, CancellationToken ct = default)
    {
        var rows = await context.PushNotifications
            .AsNoTracking()
            .Include(notification => notification.Campaign)
            .Where(notification => notification.DeletedAt == null)
            .ToListAsync(ct);

        return rows.OrderByDescending(notification => notification.CreatedAt).Take(take).ToList();
    }

    public async Task<IReadOnlyDictionary<Guid, PushDeliveryCounts>> CountDeliveriesAsync(
        IReadOnlyCollection<Guid> notificationIds,
        CancellationToken ct = default)
    {
        if (notificationIds.Count == 0)
        {
            return new Dictionary<Guid, PushDeliveryCounts>();
        }

        var ids = notificationIds.ToList();
        var groups = await context.PushDeliveries
            .Where(delivery => ids.Contains(delivery.NotificationId) && !delivery.IsTest)
            .GroupBy(delivery => new { delivery.NotificationId, delivery.Status })
            .Select(group => new
            {
                group.Key.NotificationId,
                group.Key.Status,
                Count = group.Count(),
                Opened = group.Count(delivery => delivery.OpenedAt != null),
            })
            .ToListAsync(ct);

        return groups
            .GroupBy(row => row.NotificationId)
            .ToDictionary(
                byNotification => byNotification.Key,
                byNotification =>
                {
                    int Of(PushDeliveryStatus status) => byNotification.Where(row => row.Status == status).Sum(row => row.Count);
                    return new PushDeliveryCounts(
                        byNotification.Sum(row => row.Count),
                        Of(PushDeliveryStatus.Pending),
                        Of(PushDeliveryStatus.Submitting),
                        Of(PushDeliveryStatus.Submitted),
                        Of(PushDeliveryStatus.Confirmed),
                        Of(PushDeliveryStatus.Failed),
                        Of(PushDeliveryStatus.Unknown),
                        byNotification.Sum(row => row.Opened));
                });
    }

    public async Task<int> CountRecentCampaignSendsAsync(Guid campaignId, Guid excludeId, DateTimeOffset since, CancellationToken ct = default)
    {
        var started = await context.PushNotifications
            .Where(notification => notification.CampaignId == campaignId
                && notification.Id != excludeId
                && notification.DeletedAt == null
                && (notification.Status == PushNotificationStatus.Sending
                    || notification.Status == PushNotificationStatus.Sent
                    || notification.Status == PushNotificationStatus.PartiallyFailed))
            .Select(notification => notification.SendStartedAt)
            .ToListAsync(ct);

        return started.Count(at => at is not null && at >= since);
    }

    public async Task<IReadOnlyList<PushDeliveryRow>> ListDeliveriesAsync(
        Guid notificationId,
        PushDeliveryStatus? status,
        int take,
        CancellationToken ct = default)
    {
        var query = context.PushDeliveries
            .AsNoTracking()
            .Where(delivery => delivery.NotificationId == notificationId);
        if (status is { } wanted)
        {
            query = query.Where(delivery => delivery.Status == wanted);
        }

        var rows = await query
            .Select(delivery => new
            {
                Delivery = delivery,
                delivery.Device!.Platform,
                FirstName = delivery.Device.Customer!.FirstName,
                LastName = delivery.Device.Customer.LastName,
            })
            .ToListAsync(ct);

        return rows
            .OrderByDescending(row => row.Delivery.CreatedAt)
            .Take(take)
            .Select(row => new PushDeliveryRow(row.Delivery, $"{row.FirstName} {row.LastName}".Trim(), row.Platform))
            .ToList();
    }

    public async Task<bool> TryUnscheduleAsync(Guid id, CancellationToken ct = default)
    {
        var affected = await context.PushNotifications
            .Where(notification => notification.Id == id
                && notification.DeletedAt == null
                && notification.Status == PushNotificationStatus.Scheduled
                && notification.ClaimedBy == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(notification => notification.Status, PushNotificationStatus.Draft)
                    .SetProperty(notification => notification.ScheduledFor, (DateTimeOffset?)null),
                ct);

        return affected == 1;
    }

    // ---- deliveries ----------------------------------------------------------

    public void AddDeliveries(IEnumerable<PushDelivery> deliveries) => context.PushDeliveries.AddRange(deliveries);

    public Task<PushDelivery?> GetDeliveryAsync(Guid id, CancellationToken ct = default) =>
        context.PushDeliveries.FirstOrDefaultAsync(delivery => delivery.Id == id, ct);

    // ---- references ----------------------------------------------------------

    public Task<bool> CampaignExistsAsync(Guid campaignId, CancellationToken ct = default) =>
        context.Campaigns.AnyAsync(campaign => campaign.Id == campaignId && campaign.PublishState != CampaignPublishState.Archived, ct);

    public async Task<bool> CampaignIsPublishedAsync(Guid campaignId, DateTimeOffset now, CancellationToken ct = default)
    {
        var campaign = await context.Campaigns
            .AsNoTracking()
            .Where(candidate => candidate.Id == campaignId)
            .Select(candidate => new { candidate.PublishState, candidate.EndsAt })
            .FirstOrDefaultAsync(ct);

        return campaign is not null && campaign.PublishState == CampaignPublishState.Published && campaign.EndsAt > now;
    }

    public async Task<Guid?> CampaignOfOfferAsync(Guid offerId, CancellationToken ct = default) =>
        await context.CampaignOffers
            .Where(offer => offer.Id == offerId)
            .Select(offer => (Guid?)offer.CampaignId)
            .FirstOrDefaultAsync(ct);

    public Task<int> CountServiceCategoriesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        var list = ids.ToList();
        return context.ServiceCategories.CountAsync(category => list.Contains(category.Id), ct);
    }

    // ---- audience ------------------------------------------------------------

    public async Task<IReadOnlyList<PushRecipient>> ResolveAudienceAsync(
        PushAudienceQuery query,
        DateTimeOffset now,
        CancellationToken ct = default)
    {
        var devices = context.PushDevices
            .AsNoTracking()
            .Where(device => device.IsActive && device.Customer!.IsActive);

        devices = query.Category switch
        {
            PushCategory.Marketing => devices.Where(device => context.CustomerPushPreferences
                .Any(preferences => preferences.CustomerId == device.CustomerId && preferences.PromotionsEnabled)),
            PushCategory.Engagement => devices.Where(device => context.CustomerPushPreferences
                .Any(preferences => preferences.CustomerId == device.CustomerId && preferences.EngagementEnabled)),
            _ => devices.Where(device => !context.CustomerPushPreferences
                .Any(preferences => preferences.CustomerId == device.CustomerId && !preferences.AppointmentsEnabled)),
        };

        switch (query.Kind)
        {
            case PushAudienceKind.BookedCategories:
                var categoryIds = query.CategoryIds.ToList();
                devices = devices.Where(device => context.Appointments.Any(appointment =>
                    appointment.CustomerId == device.CustomerId
                    && appointment.DeletedAt == null
                    && appointment.Status != AppointmentStatus.Cancelled
                    && appointment.Services.Any(line => line.Service.ServiceCategoryId != null
                        && categoryIds.Contains(line.Service.ServiceCategoryId.Value))));
                break;

            case PushAudienceKind.NeverVisited:
                devices = devices.Where(device => !context.Appointments.Any(appointment =>
                    appointment.CustomerId == device.CustomerId
                    && appointment.DeletedAt == null
                    && appointment.Status == AppointmentStatus.Completed));
                break;
        }

        var rows = await devices
            .Select(device => new { device.CustomerId, DeviceId = device.Id, device.Customer!.DateOfBirth })
            .ToListAsync(ct);

        if (query.Kind == PushAudienceKind.BirthdayThisMonth)
        {
            var month = TimeZoneInfo.ConvertTime(now, salonTimeZone.Zone).Month;
            rows = rows.Where(row => row.DateOfBirth is { } birthday && birthday.Month == month).ToList();
        }
        else if (query.Kind == PushAudienceKind.NotVisitedFor)
        {
            var customerIds = rows.Select(row => row.CustomerId).Distinct().ToList();
            var visits = await context.Appointments
                .AsNoTracking()
                .Where(appointment => appointment.CustomerId != null
                    && customerIds.Contains(appointment.CustomerId.Value)
                    && appointment.DeletedAt == null
                    && appointment.Status == AppointmentStatus.Completed)
                .Select(appointment => new { CustomerId = appointment.CustomerId!.Value, appointment.StartsAt })
                .ToListAsync(ct);

            var cutoff = now.AddDays(-(query.InactiveDays ?? 0));
            var lastVisit = visits
                .GroupBy(visit => visit.CustomerId)
                .ToDictionary(group => group.Key, group => group.Max(visit => visit.StartsAt));

            // Lapsed means they came before and stopped: never-visited customers have their own audience.
            rows = rows.Where(row => lastVisit.TryGetValue(row.CustomerId, out var last) && last < cutoff).ToList();
        }

        return rows
            .OrderBy(row => row.CustomerId)
            .ThenBy(row => row.DeviceId)
            .Select(row => new PushRecipient(row.CustomerId, row.DeviceId))
            .ToList();
    }

    // ---- dispatch ------------------------------------------------------------

    public async Task<IReadOnlyList<PushNotification>> ListDispatchCandidatesAsync(
        DateTimeOffset now,
        DateTimeOffset leaseCutoff,
        CancellationToken ct = default)
    {
        var rows = await context.PushNotifications
            .AsNoTracking()
            .Where(notification => notification.DeletedAt == null
                && (notification.Status == PushNotificationStatus.Scheduled || notification.Status == PushNotificationStatus.Sending))
            .ToListAsync(ct);

        return rows
            .Where(notification => notification.Status == PushNotificationStatus.Sending
                || notification.ScheduledFor <= now)
            .Where(notification => notification.ClaimedBy is null
                || (notification.ClaimedAt is not null && notification.ClaimedAt <= leaseCutoff))
            .OrderBy(notification => notification.ScheduledFor)
            .ToList();
    }

    public async Task<bool> TryClaimAsync(
        Guid id,
        string workerId,
        DateTimeOffset claimedAt,
        string? expectedClaimedBy,
        CancellationToken ct = default)
    {
        var affected = await context.PushNotifications
            .Where(notification => notification.Id == id
                && notification.DeletedAt == null
                && (notification.Status == PushNotificationStatus.Scheduled || notification.Status == PushNotificationStatus.Sending)
                && notification.ClaimedBy == expectedClaimedBy)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(notification => notification.ClaimedBy, workerId)
                    .SetProperty(notification => notification.ClaimedAt, claimedAt),
                ct);

        return affected == 1;
    }

    public async Task<PushNotification?> LoadClaimedAsync(Guid id, string workerId, CancellationToken ct = default)
    {
        var notification = await context.PushNotifications.FirstOrDefaultAsync(
            candidate => candidate.Id == id && candidate.ClaimedBy == workerId,
            ct);

        // The claim was written with a bulk UPDATE; refresh an instance this
        // context may already track so it carries the claim, not stale values.
        if (notification is not null)
        {
            await context.Entry(notification).ReloadAsync(ct);
        }

        return notification;
    }

    public async Task<IReadOnlyList<PushDelivery>> DeliveriesInStatusAsync(
        Guid notificationId,
        PushDeliveryStatus status,
        int take,
        CancellationToken ct = default) =>
        await context.PushDeliveries
            .Include(delivery => delivery.Device)
            .Where(delivery => delivery.NotificationId == notificationId && delivery.Status == status && !delivery.IsTest)
            .OrderBy(delivery => delivery.Id)
            .Take(take)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<PushDelivery>> AwaitingReceiptAsync(
        DateTimeOffset submittedBefore,
        int take,
        CancellationToken ct = default)
    {
        var waiting = await context.PushDeliveries
            .AsNoTracking()
            .Where(delivery => delivery.Status == PushDeliveryStatus.Submitted
                && delivery.TicketId != null
                && delivery.ReceiptCheckedAt == null)
            .Select(delivery => new { delivery.Id, delivery.SubmittedAt })
            .ToListAsync(ct);

        var ids = waiting
            .Where(row => row.SubmittedAt <= submittedBefore)
            .OrderBy(row => row.SubmittedAt)
            .Take(take)
            .Select(row => row.Id)
            .ToList();

        if (ids.Count == 0)
        {
            return [];
        }

        return await context.PushDeliveries
            .Include(delivery => delivery.Device)
            .Where(delivery => ids.Contains(delivery.Id))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<PushNotification>> GetNotificationsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        var list = ids.ToList();
        return await context.PushNotifications.Where(notification => list.Contains(notification.Id)).ToListAsync(ct);
    }
}
