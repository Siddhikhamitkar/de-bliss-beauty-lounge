using DeBliss.Application.Common.Exceptions;
using DeBliss.Application.Dashboard;
using DeBliss.Application.Dashboard.Ports;
using DeBliss.Application.Expenses;
using DeBliss.Application.Expenses.Dtos;
using DeBliss.Domain.Billing;
using DeBliss.Domain.Scheduling;
using DeBliss.Infrastructure.Persistence;
using DeBliss.Infrastructure.Persistence.Repositories;
using DeBliss.UnitTests.TestDoubles;

namespace DeBliss.UnitTests.Expenses;

/// <summary>
/// The front desk's daily sheet: money in by method, tips, who still owes, and
/// the cash paid out, ending in what the drawer should hold.
/// </summary>
public class SalesSummaryServiceTests : IDisposable
{
    private static readonly ExpenseActor Reception = new(null, IsOwner: false);
    private static readonly ExpenseActor Owner = new(null, IsOwner: true);

    private readonly SqliteTestDatabase _database = new();
    private readonly DeBlissDbContext _context;
    private readonly ExpenseService _expenses;
    private readonly StubStore _store = new();
    private readonly SalesSummaryService _summary;

    public SalesSummaryServiceTests()
    {
        _context = _database.CreateContext();
        var zone = new FixedSalonTimeZone(ExpenseServiceTests.SalonZone);
        _expenses = new ExpenseService(new ExpenseRepository(_context), _context, zone, _database.Clock);
        _summary = new SalesSummaryService(_store, _expenses, zone, _database.Clock);
    }

    [Fact]
    public async Task Payments_split_by_method_and_refunds_come_off_their_method()
    {
        _store.Payments.AddRange(
        [
            new SalesPaymentSnapshot(PaymentMethod.Cash, PaymentStatus.Completed, 200m),
            new SalesPaymentSnapshot(PaymentMethod.Cash, PaymentStatus.Completed, 50m),
            new SalesPaymentSnapshot(PaymentMethod.Card, PaymentStatus.Completed, 300m),
            new SalesPaymentSnapshot(PaymentMethod.Card, PaymentStatus.Refunded, 40m),
            new SalesPaymentSnapshot(PaymentMethod.BankTransfer, PaymentStatus.Completed, 100m),
            new SalesPaymentSnapshot(PaymentMethod.GiftCard, PaymentStatus.Completed, 25m),
        ]);
        _store.Tips = new SalesTipsSnapshot(35m, 4);

        var summary = await _summary.GetAsync(null, Reception);

        Assert.Equal(250m, summary.Cash);
        Assert.Equal(260m, summary.Card);
        Assert.Equal(100m, summary.BankTransfer);
        Assert.Equal(25m, summary.Other);
        Assert.Equal(635m, summary.Collected);
        Assert.Equal(35m, summary.Tips);
        Assert.Equal(4, summary.PaidInvoiceCount);
        Assert.True(summary.IsToday);
    }

    [Fact]
    public async Task Cash_in_drawer_is_cash_taken_minus_the_days_expenses()
    {
        _store.Payments.Add(new SalesPaymentSnapshot(PaymentMethod.Cash, PaymentStatus.Completed, 500m));
        _store.Payments.Add(new SalesPaymentSnapshot(PaymentMethod.Card, PaymentStatus.Completed, 900m));
        await _expenses.CreateAsync(new SaveExpenseRequest("Milk", 12m), Reception);
        await _expenses.CreateAsync(new SaveExpenseRequest("Taxi", 38m), Reception);

        var summary = await _summary.GetAsync(null, Reception);

        Assert.Equal(50m, summary.ExpensesTotal);
        Assert.Equal(2, summary.Expenses.Count);
        Assert.Equal(450m, summary.CashInDrawer);
    }

    [Fact]
    public async Task Unpaid_lists_who_still_owes_in_visit_order_and_skips_settled_bills()
    {
        var day = new DateTimeOffset(2026, 10, 3, 10, 0, 0, TimeSpan.FromHours(4));
        _store.Unpaid.AddRange(
        [
            new UnpaidBillSnapshot("NotBilled", null, null, Guid.NewGuid(), "Jay Velide", "Full Hair Color", 250m, day.AddHours(4)),
            new UnpaidBillSnapshot("Draft", Guid.NewGuid(), "INV-1", Guid.NewGuid(), "Siddhi K", "Facial", 150m, day.AddHours(1)),
            new UnpaidBillSnapshot("PartiallyPaid", Guid.NewGuid(), "INV-2", null, "Walk-in", "Polish", 0m, day),
        ]);

        var summary = await _summary.GetAsync(null, Reception);

        Assert.Equal(["Siddhi K", "Jay Velide"], summary.Unpaid.Select(bill => bill.ClientName));
        Assert.Equal(400m, summary.UnpaidTotal);
    }

    [Fact]
    public async Task Reception_is_limited_to_the_last_seven_days_and_told_where_it_starts()
    {
        var today = new DateOnly(2026, 10, 3);

        var summary = await _summary.GetAsync(today.AddDays(-6), Reception);
        Assert.False(summary.IsToday);
        Assert.Equal(today.AddDays(-6), summary.EarliestDate);

        await Assert.ThrowsAsync<ValidationFailedException>(() => _summary.GetAsync(today.AddDays(-7), Reception));

        var owner = await _summary.GetAsync(today.AddDays(-60), Owner);
        Assert.Null(owner.EarliestDate);
    }

    [Fact]
    public async Task The_day_window_is_the_salons_local_midnight_to_midnight()
    {
        await _summary.GetAsync(new DateOnly(2026, 10, 2), Owner);

        Assert.Equal(new DateTimeOffset(2026, 10, 2, 0, 0, 0, TimeSpan.FromHours(4)), _store.LastFrom);
        Assert.Equal(new DateTimeOffset(2026, 10, 3, 0, 0, 0, TimeSpan.FromHours(4)), _store.LastTo);
    }

    public void Dispose()
    {
        _context.Dispose();
        _database.Dispose();
    }

    private sealed class StubStore : ISalesSummaryReadStore
    {
        public List<SalesPaymentSnapshot> Payments { get; } = [];
        public SalesTipsSnapshot Tips { get; set; } = new(0m, 0);
        public List<UnpaidBillSnapshot> Unpaid { get; } = [];
        public DateTimeOffset LastFrom { get; private set; }
        public DateTimeOffset LastTo { get; private set; }

        public Task<IReadOnlyList<SalesPaymentSnapshot>> GetPaymentsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default)
        {
            (LastFrom, LastTo) = (from, to);
            return Task.FromResult<IReadOnlyList<SalesPaymentSnapshot>>(Payments);
        }

        public Task<SalesTipsSnapshot> GetTipsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default) =>
            Task.FromResult(Tips);

        public Task<IReadOnlyList<UnpaidBillSnapshot>> GetUnpaidAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<UnpaidBillSnapshot>>(Unpaid);
    }
}

/// <summary>The SQL behind the unpaid list, run against a real (SQLite) database.</summary>
public class SalesSummaryReadStoreTests : IDisposable
{
    private readonly SqliteTestDatabase _database = new();
    private readonly DeBlissDbContext _context;

    public SalesSummaryReadStoreTests() => _context = _database.CreateContext();

    [Fact]
    public async Task A_completed_visit_without_a_bill_is_unpaid_and_one_with_a_bill_shows_the_bill()
    {
        var start = new DateTimeOffset(2026, 10, 3, 10, 0, 0, TimeSpan.Zero);
        var categoryId = await CatalogueSeed.CategoryAsync(_context, "Hair");
        var serviceId = await CatalogueSeed.ServiceAsync(_context, categoryId, "Blow dry", 80m);
        var notBilled = await BillingSeed.AppointmentAsync(_context, null, start, AppointmentStatus.Completed,
            walkInCustomerName: "Mona", lines: [(serviceId, "Blow dry", 80m, 0)]);
        var billed = await BillingSeed.AppointmentAsync(_context, null, start.AddHours(2), AppointmentStatus.Completed,
            walkInCustomerName: "Rana", lines: [(serviceId, "Facial", 150m, 0)]);
        var invoiceId = await BillingSeed.InvoiceAsync(_context, "INV-9", billed);
        var invoice = await _context.Invoices.FindAsync(invoiceId);
        invoice!.SubTotal = 150m;
        await _context.SaveChangesAsync();

        var store = new SalesSummaryReadStore(_database.CreateContext());
        var dayStart = new DateTimeOffset(2026, 10, 3, 0, 0, 0, TimeSpan.Zero);
        var unpaid = await store.GetUnpaidAsync(dayStart, dayStart.AddDays(1));

        var visit = Assert.Single(unpaid, bill => bill.Kind == "NotBilled");
        Assert.Equal(notBilled, visit.AppointmentId);
        Assert.Equal("Mona", visit.ClientName);
        Assert.Equal(80m, visit.AmountDue);

        var draft = Assert.Single(unpaid, bill => bill.Kind == nameof(InvoiceStatus.Draft));
        Assert.Equal("INV-9", draft.InvoiceNumber);
        Assert.Equal("Rana", draft.ClientName);
        Assert.Equal(150m, draft.AmountDue);
    }

    public void Dispose()
    {
        _context.Dispose();
        _database.Dispose();
    }
}
