using DeBliss.Application.Notifications;
using DeBliss.Application.Notifications.Push;
using DeBliss.Application.Notifications.Push.Ports;
using DeBliss.Domain.Notifications;
using DeBliss.Domain.Scheduling;
using DeBliss.Infrastructure.Persistence.Repositories;
using DeBliss.UnitTests.TestDoubles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace DeBliss.UnitTests.Notifications.Push;

/// <summary>
/// Appointment notices on the Push channel: planned beside WhatsApp only for
/// customers with a registered phone, sent by their own worker, and governed
/// by the same reminder rules and lifecycle as WhatsApp.
/// </summary>
public sealed class AppointmentPushTests : IDisposable
{
    private readonly PushHarness _harness = new();

    // Clock: 2026-10-03 09:00 UTC. Salon: UTC+4. 10:00 UTC on the 6th is 2:00 PM salon time.
    private static readonly DateTimeOffset StartsAt = new(2026, 10, 6, 10, 0, 0, TimeSpan.Zero);

    public AppointmentPushTests()
    {
        ReminderSeed.DefaultRulesAsync(_harness.Context).GetAwaiter().GetResult();
    }

    public void Dispose() => _harness.Dispose();

    private ReminderPlanner Planner() => new(
        new ReminderRuleRepository(_harness.Context),
        new AppointmentReminderRepository(_harness.Context),
        _harness.Clock,
        new ReminderChannelDirectory(_harness.Context));

    /// <summary>One worker tick on its own context, as each tick gets its own scope in production.</summary>
    private async Task<AppointmentPushResult> SendDueAsync(string workerId = "push-worker")
    {
        await using var context = _harness.Database.CreateContext();
        var zone = new FixedSalonTimeZone(PushHarness.SalonZone);
        var sender = new AppointmentPushService(
            new AppointmentReminderRepository(context),
            new PushRepository(context, zone),
            _harness.Expo,
            new AppointmentPushComposer(zone),
            new ReminderWorkerIdentity(workerId),
            _harness.Options,
            context,
            _harness.Clock,
            NullLogger<AppointmentPushService>.Instance);
        return await sender.ProcessDueAsync();
    }

    private async Task<Appointment> BookAsync(Guid customerId)
    {
        var id = await SchedulingSeed.AppointmentAsync(_harness.Context, StartsAt, StartsAt.AddHours(1), customerId: customerId);
        var appointment = await _harness.Context.Appointments.Include(a => a.Services).FirstAsync(a => a.Id == id);
        await Planner().PlanForBookingAsync(appointment);
        await _harness.Context.SaveChangesAsync();
        return appointment;
    }

    private Task<List<AppointmentReminder>> RowsAsync(NotificationChannel channel) =>
        _harness.Context.AppointmentReminders.AsNoTracking().Where(row => row.Channel == channel).ToListAsync();

    [Fact]
    public async Task A_customer_with_the_app_gets_push_twins_of_every_appointment_notice()
    {
        var (customerId, _) = await _harness.SubscriberAsync("Sara");

        await BookAsync(customerId);

        var push = await RowsAsync(NotificationChannel.Push);
        var whatsApp = await RowsAsync(NotificationChannel.WhatsApp);
        Assert.Equal(3, push.Count); // confirmation + 24 h + 2 h reminders
        Assert.Equal(
            whatsApp.Select(row => (row.ReminderType, row.ScheduledAt)).OrderBy(x => x.ScheduledAt),
            push.Select(row => (row.ReminderType, row.ScheduledAt)).OrderBy(x => x.ScheduledAt));
    }

    [Fact]
    public async Task A_customer_without_the_app_gets_no_push_rows()
    {
        var customerId = await CustomerSeed.CustomerAsync(_harness.Context, "Noor", "Test");

        await BookAsync(customerId);

        Assert.Empty(await RowsAsync(NotificationChannel.Push));
        Assert.Equal(3, (await RowsAsync(NotificationChannel.WhatsApp)).Count);
    }

    [Fact]
    public async Task The_confirmation_goes_to_the_phone_in_salon_time_and_opens_the_booking()
    {
        var (customerId, token) = await _harness.SubscriberAsync("Sara");
        var appointment = await BookAsync(customerId);

        var result = await SendDueAsync();

        Assert.Equal(1, result.Sent);
        var message = Assert.Single(_harness.Expo.Sent);
        Assert.Equal(token, message.To);
        Assert.Equal("Booking confirmed", message.Title);
        Assert.Equal("Your appointment on Tue 6 Oct at 2:00 PM. See you soon!", message.Body);
        Assert.Equal($"/appointment/{appointment.Id}", message.Data["url"]);
        Assert.Equal("appointments", message.ChannelId);

        var confirmation = (await RowsAsync(NotificationChannel.Push)).Single(row => row.ReminderType == ReminderType.Confirmation);
        Assert.Equal(ReminderStatus.Sent, confirmation.Status);
        Assert.NotNull(confirmation.ProviderMessageId);

        // The WhatsApp twin is the WhatsApp worker's business and stays untouched.
        Assert.All(await RowsAsync(NotificationChannel.WhatsApp), row => Assert.Equal(ReminderStatus.Pending, row.Status));
    }

    [Fact]
    public async Task The_WhatsApp_due_scan_never_sees_push_rows()
    {
        var (customerId, _) = await _harness.SubscriberAsync("Sara");
        await BookAsync(customerId);
        var repository = new AppointmentReminderRepository(_harness.Context);
        var now = _harness.Clock.GetUtcNow();

        var whatsApp = await repository.ListDueCandidatesAsync(now, now, 50, NotificationChannel.WhatsApp);
        var push = await repository.ListDueCandidatesAsync(now, now, 50, NotificationChannel.Push);

        Assert.All(whatsApp, row => Assert.Equal(NotificationChannel.WhatsApp, row.Channel));
        Assert.All(push, row => Assert.Equal(NotificationChannel.Push, row.Channel));
        Assert.Single(push);
    }

    [Fact]
    public async Task Switching_appointments_off_in_the_app_skips_the_notice()
    {
        var (customerId, _) = await _harness.SubscriberAsync("Sara", appointments: false);
        await BookAsync(customerId);

        await SendDueAsync();

        Assert.Empty(_harness.Expo.Sent);
        var confirmation = (await RowsAsync(NotificationChannel.Push)).Single(row => row.ReminderType == ReminderType.Confirmation);
        Assert.Equal(ReminderStatus.Skipped, confirmation.Status);
        Assert.Equal(PushReminderReasons.AppointmentsSwitchedOff, confirmation.FailureReason);
    }

    [Fact]
    public async Task Cancelling_drops_pending_pushes_and_sends_one_cancellation_that_opens_bookings()
    {
        var (customerId, _) = await _harness.SubscriberAsync("Sara");
        var appointment = await BookAsync(customerId);

        appointment.Status = AppointmentStatus.Cancelled;
        await Planner().ApplyStatusChangeAsync(appointment, AppointmentStatus.Confirmed, AppointmentStatus.Cancelled);
        await _harness.Context.SaveChangesAsync();

        await SendDueAsync();

        var message = Assert.Single(_harness.Expo.Sent);
        Assert.Equal("Appointment cancelled", message.Title);
        Assert.Equal("/bookings", message.Data["url"]);

        var push = await RowsAsync(NotificationChannel.Push);
        Assert.Equal(3, push.Count(row => row.Status == ReminderStatus.Cancelled));
        Assert.Equal(ReminderStatus.Sent, push.Single(row => row.ReminderType == ReminderType.Cancellation).Status);
    }

    [Fact]
    public async Task A_no_show_drops_pending_pushes_and_invites_the_customer_to_book_again()
    {
        var (customerId, _) = await _harness.SubscriberAsync("Sara");
        var appointment = await BookAsync(customerId);

        appointment.Status = AppointmentStatus.NoShow;
        await Planner().ApplyStatusChangeAsync(appointment, AppointmentStatus.Confirmed, AppointmentStatus.NoShow);
        await _harness.Context.SaveChangesAsync();

        await SendDueAsync();

        var message = Assert.Single(_harness.Expo.Sent);
        Assert.Equal("We missed you", message.Title);
        Assert.Equal("We didn't see you for Your appointment on Tue 6 Oct at 2:00 PM. Would you like to book a new time?", message.Body);
        Assert.Equal("/bookings", message.Data["url"]);

        var push = await RowsAsync(NotificationChannel.Push);
        Assert.Equal(ReminderStatus.Sent, push.Single(row => row.ReminderType == ReminderType.Missed).Status);

        // There is no WhatsApp template for it: nothing is queued there.
        Assert.DoesNotContain(await RowsAsync(NotificationChannel.WhatsApp), row => row.ReminderType == ReminderType.Missed);
    }

    [Fact]
    public async Task A_no_show_for_a_customer_without_the_app_queues_nothing()
    {
        var customerId = await CustomerSeed.CustomerAsync(_harness.Context, "Noor", "Test");
        var appointment = await BookAsync(customerId);

        appointment.Status = AppointmentStatus.NoShow;
        await Planner().ApplyStatusChangeAsync(appointment, AppointmentStatus.Confirmed, AppointmentStatus.NoShow);
        await _harness.Context.SaveChangesAsync();

        Assert.DoesNotContain(
            await _harness.Context.AppointmentReminders.AsNoTracking().ToListAsync(),
            row => row.ReminderType == ReminderType.Missed);
    }

    [Fact]
    public async Task A_phone_Expo_reports_as_unregistered_is_switched_off()
    {
        var (customerId, _) = await _harness.SubscriberAsync("Sara");
        await BookAsync(customerId);
        _harness.Expo.Script.Enqueue(messages =>
            ExpoSendResult.FromTickets(messages.Select(_ => new ExpoTicket(false, null, "DeviceNotRegistered", "gone")).ToList()));

        var result = await SendDueAsync();

        Assert.Equal(1, result.Failed);
        Assert.False(await _harness.Context.PushDevices.AsNoTracking().AnyAsync(device => device.CustomerId == customerId && device.IsActive));
    }

    [Fact]
    public async Task No_answer_from_Expo_is_never_retried_but_a_refused_request_is()
    {
        var (customerId, _) = await _harness.SubscriberAsync("Sara");
        await BookAsync(customerId);
        _harness.Expo.Script.Enqueue(_ => ExpoSendResult.Rejected("503"));

        var first = await SendDueAsync();

        Assert.Equal(1, first.Deferred);
        var row = (await RowsAsync(NotificationChannel.Push)).Single(r => r.ReminderType == ReminderType.Confirmation);
        Assert.Equal(ReminderStatus.Pending, row.Status);
        Assert.NotNull(row.NextAttemptAt);

        _harness.Clock.Advance(TimeSpan.FromMinutes(5));
        _harness.Expo.Script.Enqueue(_ => ExpoSendResult.Ambiguous("timeout"));

        var second = await SendDueAsync();

        Assert.Equal(1, second.Failed);
        row = (await RowsAsync(NotificationChannel.Push)).Single(r => r.ReminderType == ReminderType.Confirmation);
        Assert.Equal(ReminderStatus.Failed, row.Status);
        Assert.Equal(PushReminderReasons.NoAnswer, row.FailureReason);
        Assert.Equal(2, _harness.Expo.Batches.Count);
    }

    [Fact]
    public async Task Registering_a_phone_after_booking_adds_the_upcoming_reminders_but_not_the_old_confirmation()
    {
        var customerId = await CustomerSeed.CustomerAsync(_harness.Context, "Noor", "Test");
        await BookAsync(customerId);
        var customers = new CustomerPushService(_harness.Repository, _harness.Context, _harness.Options, _harness.Clock, Planner());

        await customers.RegisterDeviceAsync(customerId, new(_harness.NewToken(), "android", null, "1.0.0"));
        await customers.RegisterDeviceAsync(customerId, new(_harness.NewToken(), "android", null, "1.0.0")); // a second phone adds nothing twice

        var push = await RowsAsync(NotificationChannel.Push);
        Assert.Equal(2, push.Count);
        Assert.All(push, row => Assert.Equal(ReminderType.Reminder, row.ReminderType));
    }

    [Fact]
    public async Task Deleting_the_account_switches_every_phone_off()
    {
        var (customerId, _) = await _harness.SubscriberAsync("Sara");
        await _harness.Customers.RegisterDeviceAsync(customerId, new(_harness.NewToken(), "android", null, "1.0.0"));

        await _harness.Customers.DeactivateAllDevicesAsync(customerId, "AccountDeleted");

        var devices = await _harness.Context.PushDevices.AsNoTracking().Where(d => d.CustomerId == customerId).ToListAsync();
        Assert.Equal(2, devices.Count);
        Assert.All(devices, device =>
        {
            Assert.False(device.IsActive);
            Assert.Equal("AccountDeleted", device.DeactivationReason);
        });
    }
}
