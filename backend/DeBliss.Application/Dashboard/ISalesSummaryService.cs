using DeBliss.Application.Dashboard.Dtos;
using DeBliss.Application.Expenses.Dtos;

namespace DeBliss.Application.Dashboard;

public interface ISalesSummaryService
{
    /// <summary>The day's summary; today when <paramref name="date"/> is null.</summary>
    Task<SalesSummaryDto> GetAsync(DateOnly? date, ExpenseActor actor, CancellationToken cancellationToken = default);
}
