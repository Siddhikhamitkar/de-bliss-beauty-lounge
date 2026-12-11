using DeBliss.Application.Notifications.Ports;
using DeBliss.Domain.Notifications;
using Microsoft.EntityFrameworkCore;

namespace DeBliss.Infrastructure.Persistence.Repositories;

/// <summary>
/// WhatsApp is always planned (its consent is checked at send time); Push is
/// planned only while the customer has an active phone, so customers without
/// the app never collect push rows in the reminder history.
/// </summary>
public sealed class ReminderChannelDirectory(DeBlissDbContext context) : IReminderChannelDirectory
{
    public async Task<IReadOnlyList<NotificationChannel>> ChannelsForAsync(Guid customerId, CancellationToken ct = default)
    {
        var hasPhone = await context.PushDevices.AnyAsync(device => device.CustomerId == customerId && device.IsActive, ct);
        return hasPhone ? [NotificationChannel.WhatsApp, NotificationChannel.Push] : [NotificationChannel.WhatsApp];
    }

    public async Task<IReadOnlyList<AppointmentReminder>> PendingRemindersForCustomerAsync(
        Guid customerId,
        DateTimeOffset after,
        CancellationToken ct = default)
    {
        var rows = await context.AppointmentReminders
            .Where(reminder => reminder.CustomerId == customerId
                && reminder.Status == ReminderStatus.Pending
                && reminder.ReminderType == ReminderType.Reminder)
            .ToListAsync(ct);

        // DateTimeOffset comparisons run in memory (SQLite cannot translate them).
        return rows.Where(reminder => reminder.ScheduledAt > after).ToList();
    }
}
