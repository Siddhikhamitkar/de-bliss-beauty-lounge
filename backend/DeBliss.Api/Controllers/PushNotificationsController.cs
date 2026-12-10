using DeBliss.Api.Security;
using DeBliss.Application.Notifications.Push;
using DeBliss.Application.Notifications.Push.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DeBliss.Api.Controllers;

/// <summary>
/// Marketing → Push Notifications (owner only). Editing never sends: only
/// <c>send</c> (with the confirmed device count) and <c>schedule</c> queue a
/// notification for the background dispatcher.
/// </summary>
[ApiController]
[Route("api/push-notifications")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.OwnerOnly)]
public sealed class PushNotificationsController(IPushNotificationService notifications) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<PushNotificationSummaryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<PushNotificationSummaryDto>>> List(CancellationToken cancellationToken) =>
        Ok(await notifications.ListAsync(cancellationToken));

    [HttpPost]
    [ProducesResponseType(typeof(PushNotificationDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PushNotificationDto>> Create(
        [FromBody] SavePushNotificationRequest request,
        CancellationToken cancellationToken)
    {
        var created = await notifications.CreateAsync(request, UserId(), cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    /// <summary>How many customers and devices an audience reaches right now, respecting their preferences.</summary>
    [HttpPost("audience-preview")]
    [ProducesResponseType(typeof(PushAudienceDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PushAudienceDto>> PreviewAudience(
        [FromBody] PushAudienceRequest request,
        CancellationToken cancellationToken) =>
        Ok(await notifications.PreviewAudienceAsync(request, cancellationToken));

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(PushNotificationDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PushNotificationDto>> Get(Guid id, CancellationToken cancellationToken) =>
        Ok(await notifications.GetAsync(id, cancellationToken));

    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(PushNotificationDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PushNotificationDto>> Update(
        Guid id,
        [FromBody] SavePushNotificationRequest request,
        CancellationToken cancellationToken) =>
        Ok(await notifications.UpdateAsync(id, request, cancellationToken));

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await notifications.DeleteAsync(id, cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:guid}/send")]
    [ProducesResponseType(typeof(PushNotificationDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PushNotificationDto>> SendNow(
        Guid id,
        [FromBody] SendPushNowRequest request,
        CancellationToken cancellationToken) =>
        Ok(await notifications.SendNowAsync(id, request, UserId(), cancellationToken));

    [HttpPost("{id:guid}/schedule")]
    [ProducesResponseType(typeof(PushNotificationDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PushNotificationDto>> Schedule(
        Guid id,
        [FromBody] SchedulePushRequest request,
        CancellationToken cancellationToken) =>
        Ok(await notifications.ScheduleAsync(id, request, UserId(), cancellationToken));

    [HttpPost("{id:guid}/unschedule")]
    [ProducesResponseType(typeof(PushNotificationDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PushNotificationDto>> Unschedule(Guid id, CancellationToken cancellationToken) =>
        Ok(await notifications.UnscheduleAsync(id, cancellationToken));

    /// <summary>Sends this notification, marked [Test], only to the devices of one customer account (e.g. the owner's own).</summary>
    [HttpPost("{id:guid}/test")]
    [ProducesResponseType(typeof(TestPushResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TestPushResultDto>> Test(
        Guid id,
        [FromBody] TestPushRequest request,
        CancellationToken cancellationToken) =>
        Ok(await notifications.SendTestAsync(id, request, cancellationToken));

    /// <summary>Per-device results; <c>status=Failed</c> lists the failed deliveries.</summary>
    [HttpGet("{id:guid}/deliveries")]
    [ProducesResponseType(typeof(IReadOnlyList<PushDeliveryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<PushDeliveryDto>>> Deliveries(
        Guid id,
        [FromQuery] string? status,
        CancellationToken cancellationToken) =>
        Ok(await notifications.ListDeliveriesAsync(id, status, cancellationToken));

    private Guid? UserId() => Guid.TryParse(User.FindFirst("sub")?.Value, out var userId) ? userId : null;
}

/// <summary>
/// The signed-in customer's push devices and notification preferences. The
/// customer is always taken from the token, never from the request.
/// </summary>
[ApiController]
[Route("api/customer/push")]
[Produces("application/json")]
[Authorize(Policy = AuthPolicies.CustomerSelf)]
public sealed class CustomerPushController(ICustomerPushService push) : ControllerBase
{
    /// <summary>Registers (or refreshes) this phone's Expo push token. Call only after the phone granted permission.</summary>
    [HttpPost("devices")]
    [ProducesResponseType(typeof(PushPreferencesDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PushPreferencesDto>> Register(
        [FromBody] RegisterPushDeviceRequest request,
        CancellationToken cancellationToken) =>
        Ok(await push.RegisterDeviceAsync(CustomerSelfIdentity.Resolve(User), request, cancellationToken));

    /// <summary>Stops this phone receiving: on sign-out, or when the phone's permission was turned off.</summary>
    [HttpPost("devices/unregister")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Unregister(
        [FromBody] UnregisterPushDeviceRequest request,
        CancellationToken cancellationToken)
    {
        await push.UnregisterDeviceAsync(CustomerSelfIdentity.Resolve(User), request, cancellationToken);
        return NoContent();
    }

    [HttpGet("preferences")]
    [ProducesResponseType(typeof(PushPreferencesDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<PushPreferencesDto>> Preferences(CancellationToken cancellationToken) =>
        Ok(await push.GetPreferencesAsync(CustomerSelfIdentity.Resolve(User), cancellationToken));

    [HttpPut("preferences")]
    [ProducesResponseType(typeof(PushPreferencesDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<PushPreferencesDto>> UpdatePreferences(
        [FromBody] UpdatePushPreferencesRequest request,
        CancellationToken cancellationToken) =>
        Ok(await push.UpdatePreferencesAsync(CustomerSelfIdentity.Resolve(User), request, cancellationToken));

    /// <summary>The app reports that the customer tapped a notification.</summary>
    [HttpPost("opened")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Opened([FromBody] PushOpenedRequest request, CancellationToken cancellationToken)
    {
        await push.MarkOpenedAsync(CustomerSelfIdentity.Resolve(User), request, cancellationToken);
        return NoContent();
    }
}
