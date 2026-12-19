using DeBliss.Application.Common.Exceptions;
using DeBliss.Application.Common.Interfaces;
using DeBliss.Application.Notifications.Push;
using DeBliss.Application.Notifications.Push.Ports;
using DeBliss.Application.Scheduling.Dtos;
using DeBliss.Application.Scheduling.TimeRequests;
using DeBliss.Application.ServiceCatalogue.Ports;
using DeBliss.Domain.Scheduling;
using Microsoft.Extensions.Logging;

namespace DeBliss.Application.Scheduling;

/// <summary>The rules for "can you fit me in?" requests, in one place.</summary>
public static class TimeRequestRules
{
    /// <summary>Salon-local window customers may ask for (start of the earliest, end of the latest treatment).</summary>
    public static readonly TimeOnly WindowStart = new(10, 0);
    public static readonly TimeOnly WindowEnd = new(21, 0);

    /// <summary>An unanswered request closes this long before the requested time.</summary>
    public static readonly TimeSpan CloseBefore = TimeSpan.FromHours(2);

    /// <summary>The salon needs at least this long to answer, so the earliest request is CloseBefore + this from now.</summary>
    public static readonly TimeSpan MinimumReplyTime = TimeSpan.FromMinutes(30);

    public static readonly TimeSpan Horizon = TimeSpan.FromDays(60);

    public const int StepMinutes = 15;
    public const int MaxOpenPerCustomer = 3;
    public const int NoteMaxLength = 300;
    public const int ReplyMaxLength = 300;
}

public sealed record TimeRequestDto(
    Guid Id,
    Guid ServiceId,
    string ServiceName,
    int DurationMinutes,
    DateTimeOffset RequestedStartsAt,
    string? Note,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    string? ReplyMessage,
    Guid? AppointmentId);

public sealed record SalonTimeRequestDto(
    Guid Id,
    Guid CustomerId,
    string CustomerName,
    string? CustomerPhone,
    Guid ServiceId,
    string ServiceName,
    int DurationMinutes,
    DateTimeOffset RequestedStartsAt,
    string? Note,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? RespondedAt,
    string? ReplyMessage,
    Guid? AppointmentId);

public sealed record CreateTimeRequestRequest(Guid ServiceId, DateTimeOffset? StartsAt, string? Note);

/// <summary>
/// Reception's answer. <c>StartsAt</c> may move the time (null keeps the
/// requested one); <c>FitInAnyway</c> books even though the calendar shows the
/// staff member as busy — reception's deliberate decision.
/// </summary>
public sealed record AcceptTimeRequestRequest(Guid? StaffId, DateTimeOffset? StartsAt, bool FitInAnyway);

public sealed record DeclineTimeRequestRequest(string? Message);

public interface ITimeRequestService
{
    Task<TimeRequestDto> CreateAsync(Guid customerId, CreateTimeRequestRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<TimeRequestDto>> ListMineAsync(Guid customerId, CancellationToken ct = default);
    Task<TimeRequestDto> CancelAsync(Guid customerId, Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<SalonTimeRequestDto>> ListAsync(bool openOnly, CancellationToken ct = default);
    Task<int> CountOpenAsync(CancellationToken ct = default);
    Task<SalonTimeRequestDto> AcceptAsync(Guid id, AcceptTimeRequestRequest request, Guid? userId, CancellationToken ct = default);
    Task<SalonTimeRequestDto> DeclineAsync(Guid id, DeclineTimeRequestRequest request, Guid? userId, CancellationToken ct = default);
}

/// <summary>
/// "Can you fit me in?" requests. A customer asks for a service at a time the
/// online calendar shows as taken; reception accepts (creating an ordinary
/// appointment, whose confirmation goes out like any booking's) or declines
/// with an optional message (sent to the customer's phone by push). A request
/// nobody answers closes two hours before the requested time.
/// </summary>
public sealed class TimeRequestService(
    ITimeRequestRepository requests,
    IServiceRepository services,
    IAppointmentService appointments,
    ISalonTimeZone salonTimeZone,
    IPushRepository push,
    IExpoPushClient expo,
    PushOptions pushOptions,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<TimeRequestService> logger) : ITimeRequestService
{
    private const int CustomerListTake = 50;
    private const int SalonListTake = 200;

    public async Task<TimeRequestDto> CreateAsync(Guid customerId, CreateTimeRequestRequest request, CancellationToken ct = default)
    {
        var errors = new ValidationErrorBuilder();
        var now = clock.GetUtcNow();
        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();

        if (request.ServiceId == Guid.Empty)
        {
            errors.Add("serviceId", "Choose a service.");
        }

        if (request.StartsAt is null)
        {
            errors.Add("startsAt", "Choose the time you would like.");
        }

        if (note is { Length: > TimeRequestRules.NoteMaxLength })
        {
            errors.Add("note", $"Keep the note to {TimeRequestRules.NoteMaxLength} characters or fewer.");
        }

        errors.ThrowIfInvalid();

        var service = await services.GetByIdAsync(request.ServiceId, ct)
            ?? throw new NotFoundException($"Service '{request.ServiceId}' was not found.");

        if (!service.IsActive || service.ServiceCategory is { IsActive: false } || !service.IsOnlineBookable)
        {
            errors.Add("serviceId", $"'{service.Name}' can't be requested online. Please contact the salon.");
            errors.ThrowIfInvalid();
        }

        var start = request.StartsAt!.Value;
        var local = TimeZoneInfo.ConvertTime(start, salonTimeZone.Zone);
        var startTime = TimeOnly.FromTimeSpan(local.TimeOfDay);
        var endTime = startTime.AddMinutes(service.DurationMinutes, out var wrapped);

        if (local.Second != 0 || local.Minute % TimeRequestRules.StepMinutes != 0)
        {
            errors.Add("startsAt", "Choose a time on the quarter hour.");
        }
        else if (startTime < TimeRequestRules.WindowStart || wrapped > 0 || endTime > TimeRequestRules.WindowEnd)
        {
            errors.Add("startsAt",
                $"Choose a time between {TimeRequestRules.WindowStart:h:mm tt} and {TimeRequestRules.WindowEnd:h:mm tt} (the treatment must end by then).");
        }
        else if (start < now + TimeRequestRules.CloseBefore + TimeRequestRules.MinimumReplyTime)
        {
            errors.Add("startsAt", "That's too soon for us to arrange. Please call or message the salon instead.");
        }
        else if (start > now + TimeRequestRules.Horizon)
        {
            errors.Add("startsAt", "Choose a time within the next 60 days.");
        }

        errors.ThrowIfInvalid();

        var open = await requests.ListOpenForCustomerAsync(customerId, now, ct);
        var day = DateOnly.FromDateTime(local.DateTime);

        if (open.Any(existing => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(existing.RequestedStartsAt, salonTimeZone.Zone).DateTime) == day))
        {
            throw new ConflictException("You already have a request waiting for that day. We'll reply to it first.");
        }

        if (open.Count >= TimeRequestRules.MaxOpenPerCustomer)
        {
            throw new ConflictException("You have several requests waiting already. We'll reply to those first.");
        }

        var timeRequest = new TimeRequest
        {
            Id = Guid.NewGuid(),
            CustomerId = customerId,
            ServiceId = service.Id,
            ServiceNameSnapshot = service.Name,
            DurationMinutesSnapshot = service.DurationMinutes,
            RequestedStartsAt = start,
            Note = note,
            Status = TimeRequestStatus.Pending,
            CreatedAt = now,
            ExpiresAt = start - TimeRequestRules.CloseBefore,
        };

        requests.Add(timeRequest);
        await unitOfWork.SaveChangesAsync(ct);

        return Map(timeRequest, now);
    }

    public async Task<IReadOnlyList<TimeRequestDto>> ListMineAsync(Guid customerId, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();

        return (await requests.ListForCustomerAsync(customerId, CustomerListTake, ct))
            .Select(request => Map(request, now))
            .ToList();
    }

    public async Task<TimeRequestDto> CancelAsync(Guid customerId, Guid id, CancellationToken ct = default)
    {
        var request = await requests.GetAsync(id, ct);

        if (request is null || request.CustomerId != customerId)
        {
            throw new NotFoundException("That request was not found.");
        }

        var now = clock.GetUtcNow();

        if (request.StatusAt(now) == TimeRequestStatus.Pending)
        {
            request.Status = TimeRequestStatus.Cancelled;
            request.RespondedAt = now;
            await unitOfWork.SaveChangesAsync(ct);
        }

        return Map(request, now);
    }

    public async Task<IReadOnlyList<SalonTimeRequestDto>> ListAsync(bool openOnly, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();

        return (await requests.ListForSalonAsync(openOnly, now, SalonListTake, ct))
            .Select(row => Map(row, now))
            .ToList();
    }

    public Task<int> CountOpenAsync(CancellationToken ct = default) =>
        requests.CountOpenAsync(clock.GetUtcNow(), ct);

    public async Task<SalonTimeRequestDto> AcceptAsync(
        Guid id,
        AcceptTimeRequestRequest request,
        Guid? userId,
        CancellationToken ct = default)
    {
        var errors = new ValidationErrorBuilder();

        if (request.StaffId is null || request.StaffId == Guid.Empty)
        {
            errors.Add("staffId", "Choose who will do the treatment.");
        }

        errors.ThrowIfInvalid();

        var timeRequest = await LoadOpenAsync(id, ct);
        var start = request.StartsAt ?? timeRequest.RequestedStartsAt;

        if (start <= clock.GetUtcNow())
        {
            errors.Add("startsAt", "Choose a time in the future.");
            errors.ThrowIfInvalid();
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);

        var notes = timeRequest.Note is null
            ? "Fit-in request from the customer."
            : $"Fit-in request from the customer. Their note: {timeRequest.Note}";

        var booked = await appointments.CreateAsync(
            new SaveAppointmentRequest(
                timeRequest.CustomerId,
                WalkInCustomerName: null,
                WalkInCustomerPhone: null,
                start,
                [new AppointmentServiceLineInput(timeRequest.ServiceId, request.StaffId!.Value)],
                notes),
            ct,
            Domain.Scheduling.AppointmentSource.Online,
            offer: null,
            fitInAnyway: request.FitInAnyway);

        var now = clock.GetUtcNow();
        timeRequest.Status = TimeRequestStatus.Accepted;
        timeRequest.AppointmentId = booked.Id;
        timeRequest.RespondedAt = now;
        timeRequest.RespondedByUserId = userId;

        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return await GetRowAsync(timeRequest.Id, ct);
    }

    public async Task<SalonTimeRequestDto> DeclineAsync(
        Guid id,
        DeclineTimeRequestRequest request,
        Guid? userId,
        CancellationToken ct = default)
    {
        var message = string.IsNullOrWhiteSpace(request.Message) ? null : request.Message.Trim();

        if (message is { Length: > TimeRequestRules.ReplyMaxLength })
        {
            throw new ValidationFailedException(new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                ["message"] = [$"Keep the message to {TimeRequestRules.ReplyMaxLength} characters or fewer."]
            });
        }

        var timeRequest = await LoadOpenAsync(id, ct);
        var now = clock.GetUtcNow();

        timeRequest.Status = TimeRequestStatus.Declined;
        timeRequest.ReplyMessage = message;
        timeRequest.RespondedAt = now;
        timeRequest.RespondedByUserId = userId;

        await unitOfWork.SaveChangesAsync(ct);

        await TellCustomerAsync(timeRequest, ct);

        return await GetRowAsync(timeRequest.Id, ct);
    }

    private async Task<TimeRequest> LoadOpenAsync(Guid id, CancellationToken ct)
    {
        var request = await requests.GetAsync(id, ct)
            ?? throw new NotFoundException("That request was not found.");

        return request.StatusAt(clock.GetUtcNow()) switch
        {
            TimeRequestStatus.Pending => request,
            TimeRequestStatus.Expired => throw new ConflictException("This request has expired: it was not answered in time."),
            TimeRequestStatus.Cancelled => throw new ConflictException("The customer cancelled this request."),
            _ => throw new ConflictException("This request has already been answered."),
        };
    }

    private async Task<SalonTimeRequestDto> GetRowAsync(Guid id, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var row = (await requests.ListForSalonAsync(openOnly: false, now, SalonListTake, ct))
            .FirstOrDefault(candidate => candidate.Request.Id == id)
            ?? throw new NotFoundException("That request was not found.");

        return Map(row, now);
    }

    /// <summary>
    /// Best effort: a push to the customer's phones when the salon could not fit
    /// them in. Accepted requests need no extra message — the new appointment
    /// sends its usual confirmation.
    /// </summary>
    private async Task TellCustomerAsync(TimeRequest request, CancellationToken ct)
    {
        if (!pushOptions.DispatchEnabled)
        {
            return;
        }

        try
        {
            var preferences = await push.GetPreferencesAsync(request.CustomerId, ct);

            if (preferences is { AppointmentsEnabled: false })
            {
                return;
            }

            var devices = (await push.ActiveDevicesForCustomerAsync(request.CustomerId, ct))
                .Where(device => device.IsActive)
                .Take(10)
                .ToList();

            if (devices.Count == 0)
            {
                return;
            }

            var local = TimeZoneInfo.ConvertTime(request.RequestedStartsAt, salonTimeZone.Zone);
            var body = request.ReplyMessage
                ?? $"Sorry, we couldn't fit you in for {request.ServiceNameSnapshot} on {local:ddd d MMM} at {local:h:mm tt}. Please choose another time.";

            var messages = devices
                .Select(device => new ExpoPushMessage(
                    device.Token,
                    "About your time request",
                    body,
                    new Dictionary<string, string> { ["url"] = "/bookings", ["kind"] = "time-request" },
                    ImageUrl: null,
                    PushRules.ChannelFor(Domain.Notifications.Push.PushCategory.Appointment)))
                .ToList();

            await expo.SendAsync(messages, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Telling customer {CustomerId} about time request {RequestId} failed.", request.CustomerId, request.Id);
        }
    }

    private static TimeRequestDto Map(TimeRequest request, DateTimeOffset now) => new(
        request.Id,
        request.ServiceId,
        request.ServiceNameSnapshot,
        request.DurationMinutesSnapshot,
        request.RequestedStartsAt,
        request.Note,
        request.StatusAt(now).ToString(),
        request.CreatedAt,
        request.ExpiresAt,
        request.ReplyMessage,
        request.AppointmentId);

    private static SalonTimeRequestDto Map(TimeRequestRow row, DateTimeOffset now) => new(
        row.Request.Id,
        row.Request.CustomerId,
        row.CustomerName,
        row.CustomerPhone,
        row.Request.ServiceId,
        row.Request.ServiceNameSnapshot,
        row.Request.DurationMinutesSnapshot,
        row.Request.RequestedStartsAt,
        row.Request.Note,
        row.Request.StatusAt(now).ToString(),
        row.Request.CreatedAt,
        row.Request.ExpiresAt,
        row.Request.RespondedAt,
        row.Request.ReplyMessage,
        row.Request.AppointmentId);
}
