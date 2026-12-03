using DeBliss.Application.Dashboard.Dtos;
using DeBliss.Application.Dashboard.Ports;
using DeBliss.Application.Expenses;
using DeBliss.Application.Expenses.Dtos;
using DeBliss.Application.Scheduling;
using DeBliss.Domain.Billing;

namespace DeBliss.Application.Dashboard;

/// <summary>
/// The front desk's end-of-day sheet: cash, card and bank transfer taken,
/// tips, who still owes, and the cash paid out as expenses. Reception sees
/// today and the six days before it; the owner sees any day.
/// </summary>
public sealed class SalesSummaryService(
    ISalesSummaryReadStore store,
    IExpenseService expenses,
    ISalonTimeZone salonTimeZone,
    TimeProvider timeProvider) : ISalesSummaryService
{
    public async Task<SalesSummaryDto> GetAsync(
        DateOnly? date,
        ExpenseActor actor,
        CancellationToken cancellationToken = default)
    {
        var zone = salonTimeZone.Zone;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), zone).Date);
        var day = date ?? today;
        ExpenseService.EnsureVisible(day, today, actor);

        var from = At(day, zone);
        var to = At(day.AddDays(1), zone);

        var payments = await store.GetPaymentsAsync(from, to, cancellationToken);
        var tips = await store.GetTipsAsync(from, to, cancellationToken);
        var unpaid = await store.GetUnpaidAsync(from, to, cancellationToken);
        var dayExpenses = await expenses.ListAsync(day, actor, cancellationToken);

        var cash = Sum(payments, PaymentMethod.Cash);
        var card = Sum(payments, PaymentMethod.Card);
        var bank = Sum(payments, PaymentMethod.BankTransfer);
        var other = payments
            .Where(payment => payment.Method is not (PaymentMethod.Cash or PaymentMethod.Card or PaymentMethod.BankTransfer))
            .Sum(Signed);
        var expensesTotal = dayExpenses.Sum(expense => expense.Amount);

        var unpaidBills = unpaid
            .Where(bill => bill.AmountDue > 0m)
            .OrderBy(bill => bill.When)
            .Select(bill => new UnpaidBillDto(
                bill.Kind,
                bill.InvoiceId,
                bill.InvoiceNumber,
                bill.AppointmentId,
                bill.ClientName,
                bill.Description,
                decimal.Round(bill.AmountDue, 2)))
            .ToList();

        return new SalesSummaryDto(
            day,
            day == today,
            actor.IsOwner ? null : today.AddDays(1 - ExpenseService.ReceptionHistoryDays),
            cash,
            card,
            bank,
            other,
            cash + card + bank + other,
            tips.Tips,
            tips.PaidInvoiceCount,
            unpaidBills.Sum(bill => bill.AmountDue),
            unpaidBills,
            expensesTotal,
            dayExpenses,
            cash - expensesTotal);
    }

    private static decimal Sum(IEnumerable<SalesPaymentSnapshot> payments, PaymentMethod method) =>
        payments.Where(payment => payment.Method == method).Sum(Signed);

    /// <summary>A refund given back that day comes off its method's total.</summary>
    private static decimal Signed(SalesPaymentSnapshot payment) =>
        payment.Status == PaymentStatus.Refunded ? -payment.Amount : payment.Amount;

    private static DateTimeOffset At(DateOnly day, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }
}
