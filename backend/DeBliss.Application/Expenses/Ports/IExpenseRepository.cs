using DeBliss.Domain.Expenses;

namespace DeBliss.Application.Expenses.Ports;

public interface IExpenseRepository
{
    /// <summary>Live (not removed) expenses on the given salon days, oldest first.</summary>
    Task<IReadOnlyList<Expense>> GetForDaysAsync(DateOnly from, DateOnly to, CancellationToken ct = default);

    /// <summary>A live expense, tracked for change; null when missing or removed.</summary>
    Task<Expense?> GetTrackedAsync(Guid id, CancellationToken ct = default);

    void Add(Expense expense);
}
