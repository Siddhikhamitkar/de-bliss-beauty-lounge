using DeBliss.Application.Identity;
using DeBliss.Application.Identity.Dtos;
using DeBliss.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DeBliss.Api.Controllers;

/// <summary>
/// Long-lived sign-ins for the customer and staff apps. The app signs in as before (login,
/// activation), then opens an app session to get a refresh token, which it keeps
/// in the phone's secure store and trades for a new short-lived access token
/// whenever the current one runs out. The website does not use this; the admin uses /api/auth/refresh.
/// </summary>
[ApiController]
[Route("api/auth/app-sessions")]
[Produces("application/json")]
public sealed class AppSessionsController(
    IAppSessionService appSessions,
    JwtTokenIssuer tokens) : ControllerBase
{
    /// <summary>Opens an app session for the signed-in customer or team member.</summary>
    /// <remarks>403 for owner and reception accounts and for a token whose password has since changed.</remarks>
    [HttpPost]
    [Authorize]
    [ProducesResponseType(typeof(AppSessionStartedDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<AppSessionStartedDto>> Start(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var userId))
        {
            return Unauthorized();
        }

        var grant = await appSessions.StartAsync(
            userId,
            User.FindFirst(AuthClaimNames.SecurityStamp)?.Value,
            cancellationToken);

        return grant is null
            ? Forbid()
            : Ok(new AppSessionStartedDto(grant.RefreshToken, grant.ExpiresAt));
    }

    /// <summary>Trades a refresh token for a new access token and the next refresh token.</summary>
    /// <remarks>
    /// The presented refresh token is used up: keep the returned one. 401 when the
    /// session has ended (signed out, password changed, unused for 90 days, or the
    /// token was replayed) — the app then asks the customer to sign in again.
    /// </remarks>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimitPolicies.SignIn)]
    [ProducesResponseType(typeof(AppSessionRenewedDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AppSessionRenewedDto>> Refresh(
        [FromBody] AppSessionTokenRequest request,
        CancellationToken cancellationToken)
    {
        var renewal = await appSessions.RenewAsync(request.RefreshToken ?? string.Empty, cancellationToken);

        if (renewal is null)
        {
            return Unauthorized(new ProblemDetails
            {
                Title = "Session ended",
                Detail = "Please sign in again.",
                Status = StatusCodes.Status401Unauthorized,
            });
        }

        return Ok(new AppSessionRenewedDto(
            tokens.Issue(renewal.User, renewal.SecurityStamp),
            renewal.RefreshToken,
            renewal.ExpiresAt,
            renewal.User));
    }

    /// <summary>Ends the app session (sign-out on the phone). Always 204.</summary>
    [HttpPost("end")]
    [AllowAnonymous]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimitPolicies.SignIn)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> End(
        [FromBody] AppSessionTokenRequest request,
        CancellationToken cancellationToken)
    {
        await appSessions.EndAsync(request.RefreshToken ?? string.Empty, cancellationToken);

        return NoContent();
    }
}

public sealed record AppSessionTokenRequest(string? RefreshToken);

public sealed record AppSessionStartedDto(string RefreshToken, DateTimeOffset RefreshTokenExpiresAt);

public sealed record AppSessionRenewedDto(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt,
    AuthUserDto User);
