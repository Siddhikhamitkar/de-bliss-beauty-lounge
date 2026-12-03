using DeBliss.Domain.Common;
using DeBliss.Domain.Identity;

namespace DeBliss.Domain.Expenses;

/// <summary>
/// Money paid out of the cash drawer, e.g. "Milk and tea" or "Taxi". Kept as
/// simple as the front desk needs: a name, an amount and the salon day it
/// belongs to. Retired rather than deleted so the day's cash report stays
/// explainable after a correction.
/// </summary>
public class Expense : AuditableEntity, ISoftDeletable
{
    public string Name { get; set; } = null!;

    /// <summary>AED, always positive; every expense is paid from the cash drawer.</summary>
    public decimal Amount { get; set; }

    /// <summary>The salon-local business day the expense counts against.</summary>
    public DateOnly ExpenseDate { get; set; }

    public Guid? CreatedByUserId { get; set; }

    public User? CreatedByUser { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }
}
