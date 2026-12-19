using DeBliss.Application.Scheduling.TimeRequests;
using DeBliss.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace DeBliss.Infrastructure.Persistence.Repositories;

/// <summary>
/// Time requests are few (a handful a day), so dates are compared and ordered
/// in memory — SQLite, used by the tests, cannot ORDER BY a DateTimeOffset.
/// </summary>
public sealed class TimeRequestRepository(DeBlissDbContext context) : ITimeRequestRepository
{
    public Task<TimeRequest?> GetAsync(Guid id, CancellationToken ct = default) =>
        context.TimeRequests.FirstOrDefaultAsync(request => request.Id == id, ct);

    public async Task<IReadOnlyList<TimeRequest>> ListForCustomerAsync(Guid customerId, int take, CancellationToken ct = default)
    {
        var rows = await context.TimeRequests
            .AsNoTracking()
            .Where(request => request.CustomerId == customerId)
            .ToListAsync(ct);

        return rows.OrderByDescending(request => request.CreatedAt).Take(take).ToList();
    }

    public async Task<IReadOnlyList<TimeRequest>> ListOpenForCustomerAsync(Guid customerId, DateTimeOffset now, CancellationToken ct = default)
    {
        var rows = await context.TimeRequests
            .AsNoTracking()
            .Where(request => request.CustomerId == customerId && request.Status == TimeRequestStatus.Pending)
            .ToListAsync(ct);

        return rows.Where(request => request.ExpiresAt > now).ToList();
    }

    public async Task<IReadOnlyList<TimeRequestRow>> ListForSalonAsync(bool openOnly, DateTimeOffset now, int take, CancellationToken ct = default)
    {
        var query = context.TimeRequests.AsNoTracking();

        if (openOnly)
        {
            query = query.Where(request => request.Status == TimeRequestStatus.Pending);
        }

        var rows = await query
            .Join(
                context.Customers.AsNoTracking(),
                request => request.CustomerId,
                customer => customer.Id,
                (request, customer) => new
                {
                    Request = request,
                    customer.FirstName,
                    customer.LastName,
                    Phone = customer.NormalizedPhoneNumber ?? customer.PhoneNumber,
                })
            .ToListAsync(ct);

        return rows
            .Where(row => !openOnly || row.Request.ExpiresAt > now)
            .OrderBy(row => row.Request.StatusAt(now) == TimeRequestStatus.Pending ? 0 : 1)
            .ThenBy(row => row.Request.StatusAt(now) == TimeRequestStatus.Pending ? row.Request.RequestedStartsAt : DateTimeOffset.MaxValue)
            .ThenByDescending(row => row.Request.RespondedAt ?? row.Request.CreatedAt)
            .Take(take)
            .Select(row => new TimeRequestRow(row.Request, $"{row.FirstName} {row.LastName}".Trim(), row.Phone))
            .ToList();
    }

    public async Task<int> CountOpenAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        var expiries = await context.TimeRequests
            .AsNoTracking()
            .Where(request => request.Status == TimeRequestStatus.Pending)
            .Select(request => request.ExpiresAt)
            .ToListAsync(ct);

        return expiries.Count(expiresAt => expiresAt > now);
    }

    public void Add(TimeRequest request) => context.TimeRequests.Add(request);
}
