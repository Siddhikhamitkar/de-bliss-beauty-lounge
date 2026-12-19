using DeBliss.Domain.Scheduling;

namespace DeBliss.Application.Scheduling.TimeRequests;

public interface ITimeRequestRepository
{
    /// <summary>Tracked.</summary>
    Task<TimeRequest?> GetAsync(Guid id, CancellationToken ct = default);

    /// <summary>The customer's requests, newest first.</summary>
    Task<IReadOnlyList<TimeRequest>> ListForCustomerAsync(Guid customerId, int take, CancellationToken ct = default);

    /// <summary>The customer's requests still waiting (status Pending, expiry after <paramref name="now"/>).</summary>
    Task<IReadOnlyList<TimeRequest>> ListOpenForCustomerAsync(Guid customerId, DateTimeOffset now, CancellationToken ct = default);

    /// <summary>Requests for the admin list: open ones first, then the most recently answered.</summary>
    Task<IReadOnlyList<TimeRequestRow>> ListForSalonAsync(bool openOnly, DateTimeOffset now, int take, CancellationToken ct = default);

    Task<int> CountOpenAsync(DateTimeOffset now, CancellationToken ct = default);

    void Add(TimeRequest request);
}

/// <summary>A request with the customer's display details, for the admin list.</summary>
public sealed record TimeRequestRow(TimeRequest Request, string CustomerName, string? CustomerPhone);
