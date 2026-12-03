using DeBliss.Application.Expenses.Ports;
using DeBliss.Domain.Expenses;
using Microsoft.EntityFrameworkCore;

namespace DeBliss.Infrastructure.Persistence.Repositories;

public sealed class ExpenseRepository(DeBlissDbContext context) : IExpenseRepository
{
    public async Task<IReadOnlyList<Expense>> GetForDaysAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var items = await context.Expenses
            .AsNoTracking()
            .Include(expense => expense.CreatedByUser)
            .Where(expense => expense.DeletedAt == null &&
                              expense.ExpenseDate >= from &&
                              expense.ExpenseDate <= to)
            .ToListAsync(ct);

        // A day holds a handful of entries; ordering in memory keeps the query
        // portable (SQLite cannot sort DateTimeOffset columns).
        return items.OrderBy(expense => expense.CreatedAt).ToList();
    }

    public Task<Expense?> GetTrackedAsync(Guid id, CancellationToken ct = default)
    {
        return context.Expenses
            .Include(expense => expense.CreatedByUser)
            .FirstOrDefaultAsync(expense => expense.Id == id && expense.DeletedAt == null, ct);
    }

    public void Add(Expense expense) => context.Expenses.Add(expense);
}
