using DeBliss.Application.Common.Exceptions;
using DeBliss.Application.Common.Interfaces;
using DeBliss.Application.Scheduling;
using DeBliss.Application.Scheduling.Dtos;
using DeBliss.Application.Scheduling.Ports;
using DeBliss.Application.Staffing.Dtos;
using DeBliss.Domain.Scheduling;

namespace DeBliss.Application.Staffing;

public sealed record SaveStaffNoteRequest(string? Note);

/// <summary>What a staff member may do to a visit they are booked on.</summary>
public interface IStaffVisitService
{
    /// <summary>Marks the visit in progress, checking the customer in first when reception has not.</summary>
    Task<StaffAppointmentDto> StartAsync(Guid staffId, Guid appointmentId, CancellationToken cancellationToken = default);

    /// <summary>Marks the visit completed. Refused while a colleague is also booked on it.</summary>
    Task<StaffAppointmentDto> CompleteAsync(Guid staffId, Guid appointmentId, CancellationToken cancellationToken = default);

    /// <summary>Saves the member's own treatment note. Never shown to the customer.</summary>
    Task<StaffAppointmentDto> SaveNoteAsync(
        Guid staffId, Guid appointmentId, SaveStaffNoteRequest request, CancellationToken cancellationToken = default);
}

public sealed class StaffVisitService(
    IAppointmentRepository appointments,
    IAppointmentService scheduling,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : IStaffVisitService
{
    /// <summary>How early a visit can be started, so tomorrow's booking is never started by mistake.</summary>
    public static readonly TimeSpan EarliestStart = TimeSpan.FromHours(2);

    internal static bool CanStart(Appointment appointment, DateTimeOffset now) =>
        appointment.Status is AppointmentStatus.Confirmed or AppointmentStatus.CheckedIn
        && appointment.StartsAt - now <= EarliestStart;

    internal static bool CanComplete(Appointment appointment, Guid staffId) =>
        appointment.Status == AppointmentStatus.InProgress
        && appointment.Services.All(line => line.StaffId == staffId);

    public async Task<StaffAppointmentDto> StartAsync(
        Guid staffId, Guid appointmentId, CancellationToken cancellationToken = default)
    {
        var appointment = await LoadOwnAsync(staffId, appointmentId, cancellationToken);

        if (!CanStart(appointment, clock.GetUtcNow()))
        {
            throw new ConflictException(
                appointment.Status is AppointmentStatus.Confirmed or AppointmentStatus.CheckedIn
                    ? "It is too early to start this visit."
                    : "This visit cannot be started now.");
        }

        if (appointment.Status == AppointmentStatus.Confirmed)
        {
            await MoveAsync(appointmentId, AppointmentStatus.CheckedIn, cancellationToken);
        }

        await MoveAsync(appointmentId, AppointmentStatus.InProgress, cancellationToken);

        return StaffMobileService.Map(appointment, staffId, clock.GetUtcNow());
    }

    public async Task<StaffAppointmentDto> CompleteAsync(
        Guid staffId, Guid appointmentId, CancellationToken cancellationToken = default)
    {
        var appointment = await LoadOwnAsync(staffId, appointmentId, cancellationToken);

        if (!CanComplete(appointment, staffId))
        {
            throw new ConflictException(appointment.Status switch
            {
                AppointmentStatus.InProgress => "A colleague is also on this visit. Reception will complete it.",
                AppointmentStatus.Completed => "This visit is already completed.",
                _ => "Start the visit before completing it."
            });
        }

        await MoveAsync(appointmentId, AppointmentStatus.Completed, cancellationToken);

        return StaffMobileService.Map(appointment, staffId, clock.GetUtcNow());
    }

    public async Task<StaffAppointmentDto> SaveNoteAsync(
        Guid staffId,
        Guid appointmentId,
        SaveStaffNoteRequest request,
        CancellationToken cancellationToken = default)
    {
        var note = request.Note?.Trim();

        if (note?.Length > SchedulingLimits.NotesMaxLength)
        {
            throw new ValidationFailedException(new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                ["note"] = [$"Notes must be {SchedulingLimits.NotesMaxLength} characters or fewer."]
            });
        }

        var appointment = await LoadOwnAsync(staffId, appointmentId, cancellationToken);

        var line = appointment.Services
            .Where(each => each.StaffId == staffId)
            .OrderBy(each => each.SortOrder)
            .First();

        line.Notes = string.IsNullOrEmpty(note) ? null : note;

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return StaffMobileService.Map(appointment, staffId, clock.GetUtcNow());
    }

    /// <summary>Goes through the scheduling module, so its transition rules and history apply.</summary>
    private Task MoveAsync(Guid appointmentId, AppointmentStatus status, CancellationToken cancellationToken) =>
        scheduling.SetStatusAsync(
            appointmentId, new SetAppointmentStatusRequest(status.ToString(), null), cancellationToken);

    /// <summary>A visit the member is not on reads as missing, so ids cannot be probed.</summary>
    private async Task<Appointment> LoadOwnAsync(
        Guid staffId, Guid appointmentId, CancellationToken cancellationToken)
    {
        var appointment = await appointments.GetByIdAsync(appointmentId, cancellationToken);

        return appointment is { DeletedAt: null } && appointment.Services.Any(line => line.StaffId == staffId)
            ? appointment
            : throw new NotFoundException($"Appointment '{appointmentId}' was not found.");
    }
}
