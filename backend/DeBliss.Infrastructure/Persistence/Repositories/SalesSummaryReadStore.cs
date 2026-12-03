using DeBliss.Application.Dashboard.Ports;
using DeBliss.Domain.Billing;
using DeBliss.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace DeBliss.Infrastructure.Persistence.Repositories;

/// <summary>
/// Read-only queries behind the front desk's daily sales sheet. Filters run in
/// SQL; the small per-day result sets are shaped in memory.
/// </summary>
public sealed class SalesSummaryReadStore(DeBlissDbContext context) : ISalesSummaryReadStore
{
    public async Task<IReadOnlyList<SalesPaymentSnapshot>> GetPaymentsAsync(
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken ct = default)
    {
        return await context.Payments
            .AsNoTracking()
            .Where(payment => payment.DeletedAt == null &&
                              (payment.Status == PaymentStatus.Completed || payment.Status == PaymentStatus.Refunded) &&
                              payment.PaidAt >= from && payment.PaidAt < to)
            .Select(payment => new SalesPaymentSnapshot(payment.Method, payment.Status, payment.Amount))
            .ToListAsync(ct);
    }

    public async Task<SalesTipsSnapshot> GetTipsAsync(
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken ct = default)
    {
        var tips = await context.Invoices
            .AsNoTracking()
            .Where(invoice => invoice.DeletedAt == null &&
                              invoice.Status == InvoiceStatus.Paid &&
                              invoice.IssuedAt >= from && invoice.IssuedAt < to)
            .Select(invoice => invoice.TipAmount)
            .ToListAsync(ct);

        return new SalesTipsSnapshot(tips.Sum(), tips.Count);
    }

    public async Task<IReadOnlyList<UnpaidBillSnapshot>> GetUnpaidAsync(
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken ct = default)
    {
        // Both sets are small by nature (open bills, and completed visits nobody
        // has billed yet), so the status filters run in SQL and the day window
        // in memory, which keeps the query portable across providers.
        var openBills = await context.Invoices
            .AsNoTracking()
            .Where(invoice => invoice.DeletedAt == null &&
                              (invoice.Status == InvoiceStatus.Draft ||
                               invoice.Status == InvoiceStatus.Issued ||
                               invoice.Status == InvoiceStatus.PartiallyPaid))
            .Select(invoice => new
            {
                invoice.Id,
                invoice.InvoiceNumber,
                invoice.AppointmentId,
                invoice.Status,
                invoice.SubTotal,
                invoice.TotalAmount,
                invoice.CreatedAt,
                VisitStart = invoice.Appointment != null ? (DateTimeOffset?)invoice.Appointment.StartsAt : null,
                CustomerFirst = invoice.Customer != null ? invoice.Customer.FirstName : null,
                CustomerLast = invoice.Customer != null ? invoice.Customer.LastName : null,
                WalkIn = invoice.Appointment != null ? invoice.Appointment.WalkInCustomerName : null,
                Items = invoice.Items.OrderBy(item => item.SortOrder).Select(item => item.Description).ToList(),
                Collected = invoice.Payments
                    .Where(payment => payment.Status == PaymentStatus.Completed && payment.DeletedAt == null)
                    .Sum(payment => (decimal?)payment.Amount),
            })
            .ToListAsync(ct);

        // Completed visits with no live bill at all: the desk still has to
        // check them out.
        var notBilled = await context.Appointments
            .AsNoTracking()
            .Where(appointment => appointment.DeletedAt == null &&
                                  appointment.Status == AppointmentStatus.Completed &&
                                  !appointment.Invoices.Any(invoice =>
                                      invoice.DeletedAt == null && invoice.Status != InvoiceStatus.Void))
            .Select(appointment => new
            {
                appointment.Id,
                appointment.StartsAt,
                appointment.BundlePriceSnapshot,
                CustomerFirst = appointment.Customer != null ? appointment.Customer.FirstName : null,
                CustomerLast = appointment.Customer != null ? appointment.Customer.LastName : null,
                appointment.WalkInCustomerName,
                Lines = appointment.Services
                    .OrderBy(line => line.SortOrder)
                    .Select(line => new { line.ServiceNameSnapshot, line.UnitPrice })
                    .ToList(),
            })
            .ToListAsync(ct);

        var results = new List<UnpaidBillSnapshot>();

        foreach (var bill in openBills)
        {
            // A visit's bill belongs to the visit's day; a counter sale to the
            // day it was opened.
            var when = bill.VisitStart ?? bill.CreatedAt;
            if (when < from || when >= to)
            {
                continue;
            }

            // A draft's total is only final at checkout; its subtotal is the
            // honest figure until then.
            var due = bill.Status == InvoiceStatus.Draft
                ? bill.SubTotal
                : bill.TotalAmount - (bill.Collected ?? 0m);

            results.Add(new UnpaidBillSnapshot(
                bill.Status.ToString(),
                bill.Id,
                bill.InvoiceNumber,
                bill.AppointmentId,
                ClientName(bill.CustomerFirst, bill.CustomerLast, bill.WalkIn),
                string.Join(", ", bill.Items),
                due,
                when));
        }

        foreach (var visit in notBilled)
        {
            if (visit.StartsAt < from || visit.StartsAt >= to)
            {
                continue;
            }

            results.Add(new UnpaidBillSnapshot(
                "NotBilled",
                null,
                null,
                visit.Id,
                ClientName(visit.CustomerFirst, visit.CustomerLast, visit.WalkInCustomerName),
                string.Join(", ", visit.Lines.Select(line => line.ServiceNameSnapshot)),
                visit.BundlePriceSnapshot ?? visit.Lines.Sum(line => line.UnitPrice),
                visit.StartsAt));
        }

        return results;
    }

    private static string ClientName(string? first, string? last, string? walkIn)
    {
        if (first is not null)
        {
            return $"{first} {last}".Trim();
        }

        return string.IsNullOrWhiteSpace(walkIn) ? "Walk-in" : walkIn;
    }
}
