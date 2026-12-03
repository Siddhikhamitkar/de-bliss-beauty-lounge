using DeBliss.Application.Common.Exceptions;
using DeBliss.Application.Common.Interfaces;
using DeBliss.Application.Expenses.Dtos;
using DeBliss.Application.Expenses.Ports;
using DeBliss.Application.Scheduling;
using DeBliss.Domain.Expenses;

namespace DeBliss.Application.Expenses;

/// <summary>
/// Cash paid out of the drawer. Every expense lands on the salon day it is
/// entered. Reception can look back seven days and correct only today's
/// entries; the owner can see and correct any day.
/// </summary>
public sealed class ExpenseService(
    IExpenseRepository expenses,
    IUnitOfWork unitOfWork,
    ISalonTimeZone salonTimeZone,
    TimeProvider timeProvider) : IExpenseService
{
    /// <summary>Reception sees today and the six days before it.</summary>
    public const int ReceptionHistoryDays = 7;

    private const int NameMaxLength = 200;
    private const decimal MaxAmount = 1_000_000m;

    public async Task<IReadOnlyList<ExpenseDto>> ListAsync(
        DateOnly? date,
        ExpenseActor actor,
        CancellationToken cancellationToken = default)
    {
        var today = Today();
        var day = date ?? today;
        EnsureVisible(day, today, actor);

        var items = await expenses.GetForDaysAsync(day, day, cancellationToken);
        return items.Select(expense => Map(expense, today, actor)).ToList();
    }

    public async Task<ExpenseDto> CreateAsync(
        SaveExpenseRequest request,
        ExpenseActor actor,
        CancellationToken cancellationToken = default)
    {
        var (name, amount) = Validate(request);
        var today = Today();

        var expense = new Expense
        {
            Id = Guid.NewGuid(),
            Name = name,
            Amount = amount,
            ExpenseDate = today,
            CreatedByUserId = actor.UserId,
        };

        expenses.Add(expense);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Map(expense, today, actor);
    }

    public async Task<ExpenseDto> UpdateAsync(
        Guid id,
        SaveExpenseRequest request,
        ExpenseActor actor,
        CancellationToken cancellationToken = default)
    {
        var (name, amount) = Validate(request);
        var today = Today();
        var expense = await GetEditableAsync(id, today, actor, cancellationToken);

        expense.Name = name;
        expense.Amount = amount;
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Map(expense, today, actor);
    }

    public async Task DeleteAsync(Guid id, ExpenseActor actor, CancellationToken cancellationToken = default)
    {
        var today = Today();
        var expense = await GetEditableAsync(id, today, actor, cancellationToken);

        expense.DeletedAt = timeProvider.GetUtcNow();
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The salon-local calendar day right now.</summary>
    public DateOnly Today() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), salonTimeZone.Zone).Date);

    /// <summary>Reception's look-back window; the owner sees every day.</summary>
    public static void EnsureVisible(DateOnly day, DateOnly today, ExpenseActor actor)
    {
        if (actor.IsOwner)
        {
            return;
        }

        if (day > today || day < today.AddDays(1 - ReceptionHistoryDays))
        {
            var errors = new ValidationErrorBuilder();
            errors.Add("date", $"Reception can view the last {ReceptionHistoryDays} days only.");
            errors.ThrowIfInvalid();
        }
    }

    private async Task<Expense> GetEditableAsync(
        Guid id,
        DateOnly today,
        ExpenseActor actor,
        CancellationToken cancellationToken)
    {
        var expense = await expenses.GetTrackedAsync(id, cancellationToken)
            ?? throw new NotFoundException("Expense not found.");

        if (!CanEdit(expense, today, actor))
        {
            var errors = new ValidationErrorBuilder();
            errors.Add("expense", "Only today's expenses can be changed. Ask the owner to correct an earlier day.");
            errors.ThrowIfInvalid();
        }

        return expense;
    }

    private static bool CanEdit(Expense expense, DateOnly today, ExpenseActor actor) =>
        actor.IsOwner || expense.ExpenseDate == today;

    private static (string Name, decimal Amount) Validate(SaveExpenseRequest request)
    {
        var errors = new ValidationErrorBuilder();
        var name = request.Name?.Trim() ?? string.Empty;

        if (name.Length == 0)
        {
            errors.Add("name", "Enter what the expense was for.");
        }
        else if (name.Length > NameMaxLength)
        {
            errors.Add("name", $"Keep the name under {NameMaxLength} characters.");
        }

        if (request.Amount is null || request.Amount <= 0m)
        {
            errors.Add("amount", "Enter an amount above zero.");
        }
        else if (request.Amount > MaxAmount)
        {
            errors.Add("amount", "That amount is too large for a cash expense.");
        }
        else if (decimal.Round(request.Amount.Value, 2) != request.Amount.Value)
        {
            errors.Add("amount", "Use at most 2 decimal places.");
        }

        errors.ThrowIfInvalid();
        return (name, request.Amount!.Value);
    }

    private static ExpenseDto Map(Expense expense, DateOnly today, ExpenseActor actor) =>
        new(
            expense.Id,
            expense.Name,
            expense.Amount,
            expense.ExpenseDate,
            expense.CreatedByUser is null
                ? null
                : $"{expense.CreatedByUser.FirstName} {expense.CreatedByUser.LastName}".Trim(),
            expense.CreatedAt,
            CanEdit(expense, today, actor));
}
