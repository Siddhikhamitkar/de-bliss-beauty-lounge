using DeBliss.Api.Security;
using DeBliss.Application.Dashboard;
using DeBliss.Application.Dashboard.Dtos;
using DeBliss.Application.Expenses;
using DeBliss.Application.Expenses.Dtos;
using DeBliss.Application.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DeBliss.Api.Controllers;

/// <summary>
/// Cash expenses paid from the drawer. Reception adds today's and may correct
/// them the same day; the owner can view and correct any day.
/// </summary>
[ApiController]
[Route("api/expenses")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.Operational)]
public sealed class ExpensesController(IExpenseService expenses) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ExpenseDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ExpenseDto>>> List(
        [FromQuery] DateOnly? date,
        CancellationToken cancellationToken)
    {
        return Ok(await expenses.ListAsync(date, Actor(), cancellationToken));
    }

    [HttpPost]
    [ProducesResponseType(typeof(ExpenseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ExpenseDto>> Create(
        [FromBody] SaveExpenseRequest request,
        CancellationToken cancellationToken)
    {
        var created = await expenses.CreateAsync(request, Actor(), cancellationToken);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(ExpenseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExpenseDto>> Update(
        Guid id,
        [FromBody] SaveExpenseRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await expenses.UpdateAsync(id, request, Actor(), cancellationToken));
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await expenses.DeleteAsync(id, Actor(), cancellationToken);
        return NoContent();
    }

    private ExpenseActor Actor() =>
        new(Guid.TryParse(User.FindFirst("sub")?.Value, out var userId) ? userId : null,
            User.IsInRole(RoleNames.Owner));
}

/// <summary>The day's cash, card, tips, unpaid bills and expenses for the front desk.</summary>
[ApiController]
[Route("api/dashboard/sales-summary")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.Operational)]
public sealed class SalesSummaryController(ISalesSummaryService summary) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(SalesSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<SalesSummaryDto>> Get(
        [FromQuery] DateOnly? date,
        CancellationToken cancellationToken)
    {
        var actor = new ExpenseActor(
            Guid.TryParse(User.FindFirst("sub")?.Value, out var userId) ? userId : null,
            User.IsInRole(RoleNames.Owner));

        return Ok(await summary.GetAsync(date, actor, cancellationToken));
    }
}
