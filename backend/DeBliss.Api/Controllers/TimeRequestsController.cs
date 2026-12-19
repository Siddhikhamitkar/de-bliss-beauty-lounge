using DeBliss.Application.Scheduling;
using DeBliss.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DeBliss.Api.Controllers;

/// <summary>
/// Reception's side of "can you fit me in?" requests: the list (open first),
/// the open count for the sidebar badge, accept (creates the appointment) and
/// decline (with an optional message pushed to the customer).
/// </summary>
[ApiController]
[Route("api/time-requests")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.Operational)]
public sealed class TimeRequestsController(ITimeRequestService timeRequests) : ControllerBase
{
    /// <remarks>Will require <c>Permissions.Scheduling.ViewAppointments</c> once authorisation exists.</remarks>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<SalonTimeRequestDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<SalonTimeRequestDto>>> List(
        [FromQuery] bool openOnly,
        CancellationToken cancellationToken)
    {
        return Ok(await timeRequests.ListAsync(openOnly, cancellationToken));
    }

    /// <remarks>Will require <c>Permissions.Scheduling.ViewAppointments</c> once authorisation exists.</remarks>
    [HttpGet("open-count")]
    [ProducesResponseType(typeof(TimeRequestCountDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<TimeRequestCountDto>> OpenCount(CancellationToken cancellationToken)
    {
        return Ok(new TimeRequestCountDto(await timeRequests.CountOpenAsync(cancellationToken)));
    }

    /// <remarks>
    /// Will require <c>Permissions.Scheduling.CreateAppointment</c> once authorisation exists.
    /// 409 when the staff member is busy (resend with <c>fitInAnyway</c> to book anyway)
    /// or when the request was already answered, cancelled or has expired.
    /// </remarks>
    [HttpPost("{id:guid}/accept")]
    [ProducesResponseType(typeof(SalonTimeRequestDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SalonTimeRequestDto>> Accept(
        Guid id,
        [FromBody] AcceptTimeRequestRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await timeRequests.AcceptAsync(id, request, CurrentUserId(), cancellationToken));
    }

    /// <remarks>Will require <c>Permissions.Scheduling.EditAppointment</c> once authorisation exists.</remarks>
    [HttpPost("{id:guid}/decline")]
    [ProducesResponseType(typeof(SalonTimeRequestDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SalonTimeRequestDto>> Decline(
        Guid id,
        [FromBody] DeclineTimeRequestRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await timeRequests.DeclineAsync(id, request, CurrentUserId(), cancellationToken));
    }

    private Guid? CurrentUserId() =>
        Guid.TryParse(User.FindFirst("sub")?.Value, out var userId) ? userId : null;
}

/// <summary>The customer's own "can you fit me in?" requests.</summary>
[ApiController]
[Route("api/customer/time-requests")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.CustomerSelf)]
public sealed class CustomerTimeRequestsController(ITimeRequestService timeRequests) : ControllerBase
{
    /// <summary>Asks the salon to fit the customer in at a time the calendar shows as taken.</summary>
    /// <remarks>
    /// Not a booking: the salon replies within about two hours during opening
    /// hours. 409 when the customer already has a request waiting for that day,
    /// or three waiting in all.
    /// </remarks>
    [HttpPost]
    [ProducesResponseType(typeof(TimeRequestDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TimeRequestDto>> Create(
        [FromBody] CreateTimeRequestRequest request,
        CancellationToken cancellationToken)
    {
        var created = await timeRequests.CreateAsync(CustomerSelfIdentity.Resolve(User), request, cancellationToken);

        return StatusCode(StatusCodes.Status201Created, created);
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<TimeRequestDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<TimeRequestDto>>> Mine(CancellationToken cancellationToken)
    {
        return Ok(await timeRequests.ListMineAsync(CustomerSelfIdentity.Resolve(User), cancellationToken));
    }

    [HttpPost("{id:guid}/cancel")]
    [ProducesResponseType(typeof(TimeRequestDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TimeRequestDto>> Cancel(Guid id, CancellationToken cancellationToken)
    {
        return Ok(await timeRequests.CancelAsync(CustomerSelfIdentity.Resolve(User), id, cancellationToken));
    }
}

public sealed record TimeRequestCountDto(int Open);
