using DeBliss.Api.Security;
using DeBliss.Application.Staffing;
using DeBliss.Application.Staffing.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DeBliss.Api.Controllers;

/// <summary>
/// The self-scoped surface a staff member uses from the future mobile app: their
/// own profile, bookings, shift pattern and clock-in/clock-out. Every route reads
/// the staff id from the signed token, so no request can name somebody else's
/// record — the id is not a parameter anywhere on this controller.
/// </summary>
[ApiController]
[Route("api/staff/me")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.StaffSelf)]
public sealed class StaffMobileController(
    IStaffMobileService mobile,
    IStaffAttendanceService attendance,
    IStaffVisitService visits,
    IStaffAppAccessService access) : ControllerBase
{
    private Guid StaffId => StaffSelfIdentity.Resolve(User);

    [HttpGet]
    [ProducesResponseType(typeof(StaffMobileProfileDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StaffMobileProfileDto>> GetProfile(CancellationToken cancellationToken)
    {
        return Ok(await mobile.GetProfileAsync(StaffId, cancellationToken));
    }

    /// <remarks>Defaults to <c>Today</c>; <c>Upcoming</c> covers the next month, <c>History</c> the last quarter.</remarks>
    [HttpGet("appointments")]
    [ProducesResponseType(typeof(IReadOnlyList<StaffAppointmentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<StaffAppointmentDto>>> GetAppointments(
        [FromQuery] StaffAppointmentScope scope,
        CancellationToken cancellationToken)
    {
        return Ok(await mobile.GetAppointmentsAsync(StaffId, scope, cancellationToken));
    }

    /// <remarks>
    /// Today plus the following six days, derived from the recurring weekly
    /// working pattern the owner maintains and the dated time off against it.
    /// </remarks>
    [HttpGet("schedule")]
    [ProducesResponseType(typeof(StaffScheduleDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StaffScheduleDto>> GetSchedule(CancellationToken cancellationToken)
    {
        return Ok(await mobile.GetScheduleAsync(StaffId, cancellationToken));
    }

    /// <remarks>Null when the staff member has not clocked in today.</remarks>
    [HttpGet("attendance/today")]
    [ProducesResponseType(typeof(StaffAttendanceDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StaffAttendanceDto?>> GetTodayAttendance(CancellationToken cancellationToken)
    {
        return Ok(await attendance.GetTodayAsync(StaffId, cancellationToken));
    }

    /// <remarks>Defaults to the last 90 days ending today.</remarks>
    [HttpGet("attendance")]
    [ProducesResponseType(typeof(IReadOnlyList<StaffAttendanceDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<StaffAttendanceDto>>> GetAttendance(
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken)
    {
        return Ok(await attendance.GetHistoryAsync(StaffId, new AttendanceQuery(from, to), cancellationToken));
    }

    /// <remarks>
    /// The server clock stamps the check-in; a client-supplied time is not
    /// accepted. Returns the day's record so the caller can render it at once.
    /// </remarks>
    [HttpPost("attendance/check-in")]
    [ProducesResponseType(typeof(StaffAttendanceDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StaffAttendanceDto>> CheckIn(CancellationToken cancellationToken)
    {
        return Ok(await attendance.CheckInAsync(StaffId, cancellationToken));
    }

    /// <remarks>Closes today's record; refused when there is no open check-in or it is already closed.</remarks>
    [HttpPost("attendance/check-out")]
    [ProducesResponseType(typeof(StaffAttendanceDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StaffAttendanceDto>> CheckOut(CancellationToken cancellationToken)
    {
        return Ok(await attendance.CheckOutAsync(StaffId, cancellationToken));
    }

    /// <summary>Undoes today's check-out, after a mistake or a break. The first check-in time is kept.</summary>
    [HttpPost("attendance/reopen")]
    [ProducesResponseType(typeof(StaffAttendanceDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StaffAttendanceDto>> ReopenAttendance(CancellationToken cancellationToken) =>
        Ok(await attendance.ReopenAsync(StaffId, cancellationToken));

    /// <summary>Marks one of the caller's own visits in progress.</summary>
    [HttpPost("appointments/{id:guid}/start")]
    [ProducesResponseType(typeof(StaffAppointmentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StaffAppointmentDto>> StartVisit(Guid id, CancellationToken cancellationToken) =>
        Ok(await visits.StartAsync(StaffId, id, cancellationToken));

    /// <summary>Marks one of the caller's own visits completed.</summary>
    [HttpPost("appointments/{id:guid}/complete")]
    [ProducesResponseType(typeof(StaffAppointmentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StaffAppointmentDto>> CompleteVisit(Guid id, CancellationToken cancellationToken) =>
        Ok(await visits.CompleteAsync(StaffId, id, cancellationToken));

    /// <summary>Saves the caller's treatment note (a colour formula, for example). Never shown to the customer.</summary>
    [HttpPost("appointments/{id:guid}/note")]
    [ProducesResponseType(typeof(StaffAppointmentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StaffAppointmentDto>> SaveNote(
        Guid id,
        [FromBody] SaveStaffNoteRequest request,
        CancellationToken cancellationToken) =>
        Ok(await visits.SaveNoteAsync(StaffId, id, request, cancellationToken));

    /// <summary>Changes the caller's own password and ends every existing sign-in.</summary>
    [HttpPost("password")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimitPolicies.SignIn)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ChangePassword(
        [FromBody] ChangeStaffPasswordRequest request,
        CancellationToken cancellationToken)
    {
        await access.ChangeOwnPasswordAsync(
            Guid.Parse(User.FindFirst("sub")!.Value), request, cancellationToken);

        return NoContent();
    }
}
