using DeBliss.Api.Security;
using DeBliss.Application.Marketing;
using DeBliss.Application.Marketing.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DeBliss.Api.Controllers;

/// <summary>
/// Marketing &amp; campaign management (owner). Thin by design: status
/// rules, overlap checks, offer validation and reporting live in
/// <see cref="ICampaignService"/>. Customers book offers through the existing
/// customer booking endpoint with a <c>campaignOfferId</c>.
/// </summary>
/// <remarks>Every action requires <c>Permissions.Marketing.ManageCampaigns</c> (owner only).</remarks>
[ApiController]
[Route("api/campaigns")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.OwnerOnly)]
public sealed class CampaignsController(ICampaignService campaigns, IPublicCampaignService customerView) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<CampaignSummaryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CampaignSummaryDto>>> List(CancellationToken cancellationToken) =>
        Ok(await campaigns.ListAsync(cancellationToken));

    [HttpPost]
    [ProducesResponseType(typeof(CampaignDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<CampaignDto>> Create([FromBody] SaveCampaignRequest request, CancellationToken cancellationToken)
    {
        var created = await campaigns.CreateAsync(request, cancellationToken);

        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    /// <summary>Practical reporting across campaigns, or one campaign with <c>campaignId</c>.</summary>
    [HttpGet("report")]
    [ProducesResponseType(typeof(CampaignReportDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<CampaignReportDto>> Report([FromQuery] Guid? campaignId, CancellationToken cancellationToken) =>
        Ok(await campaigns.GetReportAsync(campaignId, cancellationToken));

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(CampaignDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CampaignDto>> GetById(Guid id, CancellationToken cancellationToken) =>
        Ok(await campaigns.GetAsync(id, cancellationToken));

    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(CampaignDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CampaignDto>> Update(Guid id, [FromBody] SaveCampaignRequest request, CancellationToken cancellationToken) =>
        Ok(await campaigns.UpdateAsync(id, request, cancellationToken));

    /// <summary>The campaign exactly as customers would see it, whatever its status.</summary>
    [HttpGet("{id:guid}/preview")]
    [ProducesResponseType(typeof(PublicCampaignDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<PublicCampaignDto>> Preview(Guid id, CancellationToken cancellationToken) =>
        Ok(await customerView.GetPreviewAsync(id, cancellationToken));

    /// <summary>Publishes; a future start date makes it Scheduled and it goes live by itself.</summary>
    [HttpPost("{id:guid}/publish")]
    [ProducesResponseType(typeof(CampaignDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CampaignDto>> Publish(Guid id, CancellationToken cancellationToken) =>
        Ok(await campaigns.PublishAsync(id, cancellationToken));

    [HttpPost("{id:guid}/pause")]
    [ProducesResponseType(typeof(CampaignDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CampaignDto>> Pause(Guid id, CancellationToken cancellationToken) =>
        Ok(await campaigns.PauseAsync(id, cancellationToken));

    /// <summary>Resuming a paused campaign is publishing it again (with the same checks).</summary>
    [HttpPost("{id:guid}/resume")]
    [ProducesResponseType(typeof(CampaignDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CampaignDto>> Resume(Guid id, CancellationToken cancellationToken) =>
        Ok(await campaigns.PublishAsync(id, cancellationToken));

    [HttpPost("{id:guid}/unpublish")]
    [ProducesResponseType(typeof(CampaignDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CampaignDto>> Unpublish(Guid id, CancellationToken cancellationToken) =>
        Ok(await campaigns.UnpublishAsync(id, cancellationToken));

    [HttpPost("{id:guid}/archive")]
    [ProducesResponseType(typeof(CampaignDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CampaignDto>> Archive(Guid id, CancellationToken cancellationToken) =>
        Ok(await campaigns.ArchiveAsync(id, cancellationToken));

    [HttpPost("{id:guid}/offers")]
    [ProducesResponseType(typeof(CampaignDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<CampaignDto>> AddOffer(Guid id, [FromBody] SaveCampaignOfferRequest request, CancellationToken cancellationToken) =>
        Ok(await campaigns.AddOfferAsync(id, request, cancellationToken));

    [HttpPut("{id:guid}/offers/{offerId:guid}")]
    [ProducesResponseType(typeof(CampaignDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<CampaignDto>> UpdateOffer(Guid id, Guid offerId, [FromBody] SaveCampaignOfferRequest request, CancellationToken cancellationToken) =>
        Ok(await campaigns.UpdateOfferAsync(id, offerId, request, cancellationToken));

    [HttpDelete("{id:guid}/offers/{offerId:guid}")]
    [ProducesResponseType(typeof(CampaignDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CampaignDto>> RemoveOffer(Guid id, Guid offerId, CancellationToken cancellationToken) =>
        Ok(await campaigns.RemoveOfferAsync(id, offerId, cancellationToken));
}
