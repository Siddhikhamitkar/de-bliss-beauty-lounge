using DeBliss.Domain.Billing;

namespace DeBliss.Application.Dashboard.Ports;

/// <summary>A payment or refund row inside the day window.</summary>
public sealed record SalesPaymentSnapshot(PaymentMethod Method, PaymentStatus Status, decimal Amount);

/// <summary>Tips and paid-bill count for bills settled inside the window.</summary>
public sealed record SalesTipsSnapshot(decimal Tips, int PaidInvoiceCount);

/// <summary>An unpaid visit or open bill belonging to the window.</summary>
public sealed record UnpaidBillSnapshot(
    string Kind,
    Guid? InvoiceId,
    string? InvoiceNumber,
    Guid? AppointmentId,
    string ClientName,
    string Description,
    decimal AmountDue,
    DateTimeOffset When);

public interface ISalesSummaryReadStore
{
    /// <summary>Completed payments and refunds whose PaidAt falls in [from, to).</summary>
    Task<IReadOnlyList<SalesPaymentSnapshot>> GetPaymentsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default);

    /// <summary>Tips on bills marked paid (IssuedAt) in [from, to).</summary>
    Task<SalesTipsSnapshot> GetTipsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default);

    /// <summary>
    /// Open bills (draft, issued, part-paid) created in [from, to) or for a visit
    /// starting then, plus completed visits starting then that have no bill.
    /// </summary>
    Task<IReadOnlyList<UnpaidBillSnapshot>> GetUnpaidAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default);
}
