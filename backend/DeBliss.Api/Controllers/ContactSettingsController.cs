using DeBliss.Application.Settings;
using DeBliss.Application.Settings.Dtos;
using DeBliss.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DeBliss.Api.Controllers;

/// <summary>The salon's contact details (the reception WhatsApp number).</summary>
[ApiController]
[Route("api/settings/contact")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.Operational)]
public sealed class ContactSettingsController(ISettingsService settings) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(ContactSettingsDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ContactSettingsDto>> Get(CancellationToken cancellationToken)
    {
        return Ok(await settings.GetContactAsync(cancellationToken));
    }

    /// <summary>Sets the WhatsApp number shown on the website and app; empty hides the WhatsApp links.</summary>
    [HttpPut]
    [Authorize(Policy = AuthPolicies.OwnerOnly)]
    [ProducesResponseType(typeof(ContactSettingsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ContactSettingsDto>> Update(
        [FromBody] SaveContactSettingsRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await settings.UpdateContactAsync(request, cancellationToken));
    }
}

/// <summary>Public: what the website and app need to show WhatsApp links and offer time requests.</summary>
[ApiController]
[Route("api/public/salon-contact")]
[Produces("application/json")]
[AllowAnonymous]
public sealed class PublicSalonContactController(ISettingsService settings) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(PublicSalonContactDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<PublicSalonContactDto>> Get(CancellationToken cancellationToken)
    {
        return Ok(await settings.GetPublicContactAsync(cancellationToken));
    }
}
