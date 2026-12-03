namespace DeBliss.Application.Expenses.Dtos;

/// <summary>One cash expense as the desk sees it.</summary>
public sealed record ExpenseDto(
    Guid Id,
    string Name,
    decimal Amount,
    DateOnly ExpenseDate,
    string? CreatedByName,
    DateTimeOffset CreatedAt,
    bool CanEdit);

/// <summary>Add or correct an expense: a name and an amount, nothing more.</summary>
public sealed record SaveExpenseRequest(string? Name, decimal? Amount);

/// <summary>Who is acting: reception is limited to today, the owner to nothing.</summary>
public sealed record ExpenseActor(Guid? UserId, bool IsOwner);
