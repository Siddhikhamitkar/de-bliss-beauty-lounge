using DeBliss.Api.Security;
using DeBliss.Application.Staffing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DeBliss.Api.Controllers;

/// <summary>The owner gives, resets and removes a team member's staff-app login.</summary>
[ApiController]
[Route("api/staff/{staffId:guid}/app-access")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.OwnerOnly)]
public sealed class StaffAppAccessController(IStaffAppAccessService access) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(StaffAppAccessDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StaffAppAccessDto>> Get(Guid staffId, CancellationToken cancellationToken) =>
        Ok(await access.GetAsync(staffId, cancellationToken));

    /// <summary>Creates the login, or resets its email and password.</summary>
    [HttpPut]
    [ProducesResponseType(typeof(StaffAppAccessDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StaffAppAccessDto>> Save(
        Guid staffId,
        [FromBody] SaveStaffAppAccessRequest request,
        CancellationToken cancellationToken) =>
        Ok(await access.SaveAsync(staffId, request, cancellationToken));

    /// <summary>Switches the login off and signs out every phone.</summary>
    [HttpDelete]
    [ProducesResponseType(typeof(StaffAppAccessDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StaffAppAccessDto>> Disable(Guid staffId, CancellationToken cancellationToken) =>
        Ok(await access.DisableAsync(staffId, cancellationToken));
}
