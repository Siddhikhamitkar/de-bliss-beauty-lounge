using DeBliss.Application.Expenses.Dtos;

namespace DeBliss.Application.Dashboard.Dtos;

/// <summary>
/// One salon day's money at the front desk: what came in by method, the tips
/// on top, what is still owed and by whom, and the cash paid out as expenses.
/// Collections follow the payment's own time, so a bill paid today for an
/// earlier visit counts today. Refunds made that day reduce their method.
/// </summary>
public sealed record SalesSummaryDto(
    DateOnly Date,
    bool IsToday,
    DateOnly? EarliestDate,
    decimal Cash,
    decimal Card,
    decimal BankTransfer,
    decimal Other,
    decimal Collected,
    decimal Tips,
    int PaidInvoiceCount,
    decimal UnpaidTotal,
    IReadOnlyList<UnpaidBillDto> Unpaid,
    decimal ExpensesTotal,
    IReadOnlyList<ExpenseDto> Expenses,
    decimal CashInDrawer);

/// <summary>
/// A visit or bill not yet paid in full. <see cref="Kind"/> is "NotBilled" for a
/// completed visit with no bill yet, otherwise the open bill's status.
/// </summary>
public sealed record UnpaidBillDto(
    string Kind,
    Guid? InvoiceId,
    string? InvoiceNumber,
    Guid? AppointmentId,
    string ClientName,
    string Description,
    decimal AmountDue);
