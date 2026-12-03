using DeBliss.Application.Common.Exceptions;
using DeBliss.Application.Expenses;
using DeBliss.Application.Expenses.Dtos;
using DeBliss.Infrastructure.Persistence;
using DeBliss.Infrastructure.Persistence.Repositories;
using DeBliss.UnitTests.TestDoubles;
using Microsoft.EntityFrameworkCore;

namespace DeBliss.UnitTests.Expenses;

/// <summary>
/// Cash expenses: a name and an amount, booked on the salon's local day.
/// Reception adds and corrects today's entries and looks back seven days; the
/// owner sees and corrects any day.
/// </summary>
public class ExpenseServiceTests : IDisposable
{
    // UTC+4 like the salon: 09:00 UTC on 3 Oct is 13:00 local, still 3 Oct.
    internal static readonly TimeZoneInfo SalonZone =
        TimeZoneInfo.CreateCustomTimeZone("Salon", TimeSpan.FromHours(4), "Salon", "Salon");

    private static readonly ExpenseActor Reception = new(null, IsOwner: false);
    private static readonly ExpenseActor Owner = new(null, IsOwner: true);

    private readonly SqliteTestDatabase _database = new();
    private readonly DeBlissDbContext _context;
    private readonly ExpenseService _expenses;

    public ExpenseServiceTests()
    {
        _context = _database.CreateContext();
        _expenses = new ExpenseService(
            new ExpenseRepository(_context),
            _context,
            new FixedSalonTimeZone(SalonZone),
            _database.Clock);
    }

    [Fact]
    public async Task An_expense_is_booked_on_todays_salon_day_with_a_trimmed_name()
    {
        var created = await _expenses.CreateAsync(new SaveExpenseRequest("  Milk and tea ", 12.5m), Reception);

        Assert.Equal("Milk and tea", created.Name);
        Assert.Equal(12.5m, created.Amount);
        Assert.Equal(new DateOnly(2026, 10, 3), created.ExpenseDate);
        Assert.True(created.CanEdit);

        var listed = await _expenses.ListAsync(null, Reception);
        Assert.Single(listed);
    }

    [Fact]
    public async Task Late_evening_utc_already_counts_as_the_next_salon_day()
    {
        // 21:00 UTC on 3 Oct is 01:00 on 4 Oct in the salon.
        _database.Clock.Advance(TimeSpan.FromHours(12));

        var created = await _expenses.CreateAsync(new SaveExpenseRequest("Taxi", 30m), Reception);

        Assert.Equal(new DateOnly(2026, 10, 4), created.ExpenseDate);
    }

    [Theory]
    [InlineData("", 10)]
    [InlineData("Tea", 0)]
    [InlineData("Tea", -5)]
    [InlineData("Tea", 1.005)]
    public async Task A_missing_name_or_a_bad_amount_is_rejected(string name, double amount)
    {
        await Assert.ThrowsAsync<ValidationFailedException>(() =>
            _expenses.CreateAsync(new SaveExpenseRequest(name, (decimal)amount), Reception));

        Assert.Empty(await _context.Expenses.ToListAsync());
    }

    [Fact]
    public async Task Reception_can_correct_today_but_not_an_earlier_day()
    {
        var expense = await _expenses.CreateAsync(new SaveExpenseRequest("Tea", 10m), Reception);

        var fixedToday = await _expenses.UpdateAsync(expense.Id, new SaveExpenseRequest("Tea and milk", 15m), Reception);
        Assert.Equal(15m, fixedToday.Amount);

        _database.Clock.Advance(TimeSpan.FromDays(1));

        await Assert.ThrowsAsync<ValidationFailedException>(() =>
            _expenses.UpdateAsync(expense.Id, new SaveExpenseRequest("Tea", 1m), Reception));
        await Assert.ThrowsAsync<ValidationFailedException>(() =>
            _expenses.DeleteAsync(expense.Id, Reception));

        var ownerFix = await _expenses.UpdateAsync(expense.Id, new SaveExpenseRequest("Tea", 12m), Owner);
        Assert.Equal(12m, ownerFix.Amount);
    }

    [Fact]
    public async Task A_removed_expense_disappears_from_the_list_but_stays_in_the_table()
    {
        var expense = await _expenses.CreateAsync(new SaveExpenseRequest("Tea", 10m), Reception);

        await _expenses.DeleteAsync(expense.Id, Reception);

        Assert.Empty(await _expenses.ListAsync(null, Reception));
        await using var verify = _database.CreateContext();
        Assert.NotNull((await verify.Expenses.SingleAsync()).DeletedAt);
    }

    [Fact]
    public async Task Reception_sees_seven_days_back_and_the_owner_sees_any_day()
    {
        var today = new DateOnly(2026, 10, 3);

        await _expenses.ListAsync(today.AddDays(-6), Reception);
        await Assert.ThrowsAsync<ValidationFailedException>(() => _expenses.ListAsync(today.AddDays(-7), Reception));
        await Assert.ThrowsAsync<ValidationFailedException>(() => _expenses.ListAsync(today.AddDays(1), Reception));

        await _expenses.ListAsync(today.AddDays(-90), Owner);
    }

    [Fact]
    public async Task Changing_a_missing_expense_is_not_found()
    {
        await Assert.ThrowsAsync<NotFoundException>(() =>
            _expenses.UpdateAsync(Guid.NewGuid(), new SaveExpenseRequest("Tea", 1m), Owner));
    }

    public void Dispose()
    {
        _context.Dispose();
        _database.Dispose();
    }
}
