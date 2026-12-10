using DeBliss.Application.Marketing;
using DeBliss.Application.Marketing.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DeBliss.Api.Controllers;

/// <summary>
/// The customer offers page (website and app). Anonymous: it carries only
/// published marketing content and live slot counts. Responses are never
/// cached by intermediaries — remaining slots and expiry must be current —
/// and dates, status and eligibility are all decided here, never by the
/// client. Only data is returned; layout is one of the clients' own
/// templates, named by the campaign's theme.
/// </summary>
[ApiController]
[Route("api/public")]
[Produces("application/json")]
[AllowAnonymous]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PublicCampaignsController(IPublicCampaignService campaigns) : ControllerBase
{
    /// <summary>The live campaign with its flash and monthly offers, or <c>campaign: null</c> when nothing is running.</summary>
    [HttpGet("campaigns/active")]
    [ProducesResponseType(typeof(ActiveCampaignResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<ActiveCampaignResponse>> GetActive(CancellationToken cancellationToken) =>
        Ok(await campaigns.GetActiveAsync(cancellationToken));

    [HttpGet("campaigns/{id:guid}")]
    [ProducesResponseType(typeof(PublicCampaignDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PublicCampaignDto>> GetCampaign(Guid id, CancellationToken cancellationToken) =>
        Ok(await campaigns.GetCampaignAsync(id, cancellationToken));

    [HttpGet("offers/{id:guid}")]
    [ProducesResponseType(typeof(PublicOfferResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PublicOfferResponse>> GetOffer(Guid id, CancellationToken cancellationToken) =>
        Ok(await campaigns.GetOfferAsync(id, cancellationToken));

    /// <summary>Bookable starts for one offer on one salon-local day, after the offer's rules and the live calendar.</summary>
    [HttpGet("offers/{id:guid}/availability")]
    [ProducesResponseType(typeof(OfferAvailabilityDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OfferAvailabilityDto>> GetAvailability(
        Guid id,
        [FromQuery] DateOnly date,
        CancellationToken cancellationToken) =>
        Ok(await campaigns.GetAvailabilityAsync(id, date, cancellationToken));
}
