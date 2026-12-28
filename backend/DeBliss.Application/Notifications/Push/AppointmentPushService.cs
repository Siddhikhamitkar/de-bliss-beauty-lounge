using System.Globalization;
using DeBliss.Application.Common.Interfaces;
using DeBliss.Application.Notifications.Ports;
using DeBliss.Application.Notifications.Push.Ports;
using DeBliss.Application.Scheduling;
using DeBliss.Domain.Notifications;
using DeBliss.Domain.Notifications.Push;
using DeBliss.Domain.Scheduling;
using Microsoft.Extensions.Logging;

namespace DeBliss.Application.Notifications.Push;

public sealed record AppointmentPushResult(int Sent, int Failed, int Skipped, int Cancelled, int Deferred)
{
    public static readonly AppointmentPushResult Empty = new(0, 0, 0, 0, 0);
    public int Processed => Sent + Failed + Skipped + Cancelled + Deferred;
}

public interface IAppointmentPushService
{
    /// <summary>Sends the due appointment notices planned for the Push channel.</summary>
    Task<AppointmentPushResult> ProcessDueAsync(CancellationToken ct = default);
}

/// <summary>The text of an appointment notice on the lock screen, in salon-local time.</summary>
public sealed class AppointmentPushComposer(ISalonTimeZone salonTimeZone)
{
    public (string Title, string Body, string Url) Compose(ReminderType type, Appointment appointment)
    {
        var local = TimeZoneInfo.ConvertTime(appointment.StartsAt, salonTimeZone.Zone);
        var when = $"{local.ToString("ddd d MMM", CultureInfo.InvariantCulture)} at {local.ToString("h:mm tt", CultureInfo.InvariantCulture)}";

        var services = appointment.ServiceBundle?.Name
            ?? string.Join(", ", appointment.Services
                .Select(line => line.ServiceNameSnapshot)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase));
        var what = string.IsNullOrWhiteSpace(services) ? "Your appointment" : services;

        var detail = $"/appointment/{appointment.Id}";

        return type switch
        {
            ReminderType.Confirmation => ("Booking confirmed", $"{what} on {when}. See you soon!", detail),
            ReminderType.Reminder => ("Appointment reminder", $"{what} on {when}.", detail),
            ReminderType.Rescheduled => ("Appointment moved", $"{what} is now on {when}.", detail),
            ReminderType.Cancellation => ("Appointment cancelled", $"{what} on {when} was cancelled. Tap to book again.", "/bookings"),
            ReminderType.Missed => ("We missed you", $"We didn't see you for {what} on {when}. Would you like to book a new time?", "/bookings"),
            _ => ("De Bliss", $"{what} on {when}.", detail)
        };
    }
}

/// <summary>
/// Sends the Push-channel rows of the reminder queue: the same claim, lease
/// and appointment checks as the WhatsApp worker, then the customer's
/// "Appointments" switch and active phones. "Sent" means Expo accepted the
/// message for at least one phone — not that the customer saw it. Receipts
/// are not followed up for these notices; a phone Expo already reports as
/// unregistered is switched off straight away.
/// </summary>
public sealed class AppointmentPushService(
    IAppointmentReminderRepository reminders,
    IPushRepository push,
    IExpoPushClient expo,
    AppointmentPushComposer composer,
    ReminderWorkerIdentity worker,
    PushOptions options,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<AppointmentPushService> logger) : IAppointmentPushService
{
    public const int MaxBatchSize = 50;
    public static readonly TimeSpan ClaimLease = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan RetryBackoff = TimeSpan.FromMinutes(2);

    private enum Outcome { Sent, Failed, Skipped, Cancelled, Deferred }

    public async Task<AppointmentPushResult> ProcessDueAsync(CancellationToken ct = default)
    {
        var now = timeProvider.GetUtcNow();
        var candidates = await reminders.ListDueCandidatesAsync(now, now - ClaimLease, MaxBatchSize, NotificationChannel.Push, ct);
        int sent = 0, failed = 0, skipped = 0, cancelled = 0, deferred = 0;

        foreach (var candidate in candidates)
        {
            ct.ThrowIfCancellationRequested();

            if (!await reminders.TryClaimAsync(candidate.Id, worker.Id, now, candidate.ClaimedBy, ct))
            {
                continue;
            }

            var reminder = await reminders.LoadClaimedAsync(candidate.Id, worker.Id, ct);
            if (reminder is null)
            {
                continue;
            }

            var outcome = await ProcessOneAsync(reminder, now, ct);
            await unitOfWork.SaveChangesAsync(ct);

            switch (outcome)
            {
                case Outcome.Sent: sent++; break;
                case Outcome.Failed: failed++; break;
                case Outcome.Skipped: skipped++; break;
                case Outcome.Cancelled: cancelled++; break;
                case Outcome.Deferred: deferred++; break;
            }
        }

        return new AppointmentPushResult(sent, failed, skipped, cancelled, deferred);
    }

    private async Task<Outcome> ProcessOneAsync(AppointmentReminder reminder, DateTimeOffset now, CancellationToken ct)
    {
        var appointment = reminder.Appointment;

        if (appointment is null || appointment.DeletedAt is not null)
        {
            return Close(reminder, ReminderStatus.Cancelled, ReminderFailureReasons.AppointmentDeleted);
        }

        if (appointment.Status is AppointmentStatus.Cancelled or AppointmentStatus.Completed or AppointmentStatus.NoShow)
        {
            var isClosingNotice =
                (reminder.ReminderType == ReminderType.Cancellation && appointment.Status == AppointmentStatus.Cancelled)
                || (reminder.ReminderType == ReminderType.Missed && appointment.Status == AppointmentStatus.NoShow);

            if (!isClosingNotice)
            {
                var reason = appointment.Status switch
                {
                    AppointmentStatus.Completed => ReminderFailureReasons.AppointmentCompleted,
                    AppointmentStatus.NoShow => ReminderFailureReasons.AppointmentNoShow,
                    _ => ReminderFailureReasons.AppointmentCancelled
                };
                return Close(reminder, ReminderStatus.Cancelled, reason);
            }
        }

        if (reminder.ReminderType == ReminderType.Reminder && appointment.StartsAt <= now)
        {
            return Close(reminder, ReminderStatus.Skipped, ReminderFailureReasons.AppointmentStarted);
        }

        var preferences = await push.GetPreferencesAsync(reminder.CustomerId, ct) ?? CustomerPushPreferences.Defaults(reminder.CustomerId);
        if (!preferences.AppointmentsEnabled)
        {
            return Close(reminder, ReminderStatus.Skipped, PushReminderReasons.AppointmentsSwitchedOff);
        }

        var devices = await push.ActiveDevicesForCustomerAsync(reminder.CustomerId, ct);
        if (devices.Count == 0)
        {
            return Close(reminder, ReminderStatus.Skipped, PushReminderReasons.NoActivePhone);
        }

        var (title, body, url) = composer.Compose(reminder.ReminderType, appointment);
        var data = new Dictionary<string, string> { ["url"] = url, ["reminderId"] = reminder.Id.ToString() };
        var channel = PushRules.ChannelFor(PushCategory.Appointment);
        var messages = devices
            .Select(device => new ExpoPushMessage(device.Token, title, body, data, null, channel))
            .ToList();

        ExpoSendResult result;
        try
        {
            result = await expo.SendAsync(messages, ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            result = ExpoSendResult.Ambiguous(exception.Message);
        }

        reminder.AttemptCount++;
        reminder.LastAttemptAt = now;
        reminder.ClaimedBy = null;
        reminder.ClaimedAt = null;

        switch (result.Outcome)
        {
            case ExpoSendOutcome.Rejected when reminder.AttemptCount < Math.Max(1, options.MaxAttempts):
                // Expo refused the whole request: nothing went out, so a retry cannot duplicate.
                reminder.FailureReason = Trim($"Expo refused the request: {result.Error}");
                reminder.NextAttemptAt = now.Add(RetryBackoff * reminder.AttemptCount);
                return Outcome.Deferred;

            case ExpoSendOutcome.Rejected:
                return Fail(reminder, $"Expo refused the request: {result.Error}");

            case ExpoSendOutcome.Ambiguous:
                // It may have gone out; sending again could give the customer two copies.
                return Fail(reminder, PushReminderReasons.NoAnswer);
        }

        var accepted = 0;
        string? firstTicket = null;
        string? firstError = null;

        for (var index = 0; index < devices.Count && index < result.Tickets.Count; index++)
        {
            var ticket = result.Tickets[index];
            if (ticket.Ok)
            {
                accepted++;
                firstTicket ??= ticket.Id;
                continue;
            }

            firstError ??= ticket.ErrorCode ?? ticket.Message;
            if (ticket.ErrorCode == "DeviceNotRegistered")
            {
                CustomerPushService.Deactivate(devices[index], "DeviceNotRegistered", now);
            }
        }

        if (accepted == 0)
        {
            return Fail(reminder, $"Expo did not accept it for any phone ({firstError ?? "no ticket"}).");
        }

        reminder.Status = ReminderStatus.Sent;
        reminder.SentAt = now;
        reminder.ProviderMessageId = firstTicket is { Length: > 0 and <= 64 } ? firstTicket : null;
        reminder.FailureReason = null;
        reminder.NextAttemptAt = null;

        logger.LogInformation(
            "Appointment push {ReminderId} accepted by Expo for {Accepted} of {Devices} phone(s).",
            reminder.Id, accepted, devices.Count);

        return Outcome.Sent;
    }

    private static Outcome Close(AppointmentReminder reminder, ReminderStatus status, string reason)
    {
        reminder.Status = status;
        reminder.FailureReason = reason;
        reminder.ClaimedBy = null;
        reminder.ClaimedAt = null;
        reminder.NextAttemptAt = null;
        return status == ReminderStatus.Cancelled ? Outcome.Cancelled : Outcome.Skipped;
    }

    private static Outcome Fail(AppointmentReminder reminder, string reason)
    {
        reminder.Status = ReminderStatus.Failed;
        reminder.FailureReason = Trim(reason);
        reminder.NextAttemptAt = null;
        return Outcome.Failed;
    }

    private static string Trim(string value) => value.Length <= 500 ? value : value[..500];
}

/// <summary>Why a push appointment notice was skipped or failed, as shown in the reminder history.</summary>
public static class PushReminderReasons
{
    public const string AppointmentsSwitchedOff = "The customer switched appointment notifications off in the app.";
    public const string NoActivePhone = "No phone is signed in to the app with notifications on.";
    public const string NoAnswer = "No answer from Expo; not sent again so the customer cannot get it twice.";
}
