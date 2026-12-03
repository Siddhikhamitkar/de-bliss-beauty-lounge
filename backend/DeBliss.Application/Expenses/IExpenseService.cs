using DeBliss.Application.Expenses.Dtos;

namespace DeBliss.Application.Expenses;

public interface IExpenseService
{
    Task<IReadOnlyList<ExpenseDto>> ListAsync(DateOnly? date, ExpenseActor actor, CancellationToken cancellationToken = default);

    Task<ExpenseDto> CreateAsync(SaveExpenseRequest request, ExpenseActor actor, CancellationToken cancellationToken = default);

    Task<ExpenseDto> UpdateAsync(Guid id, SaveExpenseRequest request, ExpenseActor actor, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, ExpenseActor actor, CancellationToken cancellationToken = default);
}
