using DeBliss.Application.Common.Exceptions;
using DeBliss.Application.Common.Interfaces;
using DeBliss.Application.Notifications.Push.Dtos;
using DeBliss.Application.Notifications.Push.Ports;
using DeBliss.Domain.Notifications.Push;

namespace DeBliss.Application.Notifications.Push;

public interface ICustomerPushService
{
    Task<PushPreferencesDto> RegisterDeviceAsync(Guid customerId, RegisterPushDeviceRequest request, CancellationToken ct = default);
    Task UnregisterDeviceAsync(Guid customerId, UnregisterPushDeviceRequest request, CancellationToken ct = default);

    /// <summary>Stops every phone of the customer receiving, e.g. when they delete their sign-in account.</summary>
    Task DeactivateAllDevicesAsync(Guid customerId, string reason, CancellationToken ct = default);
    Task<PushPreferencesDto> GetPreferencesAsync(Guid customerId, CancellationToken ct = default);
    Task<PushPreferencesDto> UpdatePreferencesAsync(Guid customerId, UpdatePushPreferencesRequest request, CancellationToken ct = default);
    Task MarkOpenedAsync(Guid customerId, PushOpenedRequest request, CancellationToken ct = default);
}

/// <summary>
/// The customer's own push surface. Identity always comes from the token, so
/// a customer can only touch their own devices, preferences and deliveries.
/// A device exists only after the phone granted permission; the app removes
/// it again when permission is withdrawn, so nobody counts as subscribed
/// without the operating system's permission.
/// </summary>
public sealed class CustomerPushService(
    IPushRepository push,
    IUnitOfWork unitOfWork,
    PushOptions options,
    TimeProvider timeProvider,
    ReminderPlanner? reminderPlanner = null) : ICustomerPushService
{
    public static readonly IReadOnlySet<string> UnregisterReasons =
        new HashSet<string>(StringComparer.Ordinal) { "SignedOut", "PermissionDenied" };

    public async Task<PushPreferencesDto> RegisterDeviceAsync(
        Guid customerId,
        RegisterPushDeviceRequest request,
        CancellationToken ct = default)
    {
        var errors = new ValidationErrorBuilder();
        var token = request.Token?.Trim();
        if (!PushRules.IsValidToken(token))
        {
            errors.Add("token", "This is not an Expo push token.");
        }

        PushPlatform platform = default;
        if (!Enum.TryParse(request.Platform, ignoreCase: true, out platform) || !Enum.IsDefined(platform))
        {
            errors.Add("platform", "Platform must be ios or android.");
        }

        var installationId = string.IsNullOrWhiteSpace(request.InstallationId) ? null : request.InstallationId.Trim();
        if (installationId is not null && !PushRules.IsValidInstallationId(installationId))
        {
            errors.Add("installationId", "Installation id is not valid.");
        }

        var appVersion = string.IsNullOrWhiteSpace(request.AppVersion) ? null : request.AppVersion.Trim();
        if (appVersion is { Length: > 40 })
        {
            errors.Add("appVersion", "App version is too long.");
        }

        errors.ThrowIfInvalid();

        var now = timeProvider.GetUtcNow();
        var device = await push.FindDeviceByTokenAsync(token!, ct);
        if (device is null)
        {
            device = new PushDevice { Id = Guid.NewGuid(), Token = token! };
            push.AddDevice(device);
        }

        // A phone that switched accounts moves its token to the signed-in customer.
        device.CustomerId = customerId;
        device.Platform = platform;
        device.InstallationId = installationId;
        device.AppVersion = appVersion;
        device.IsActive = true;
        device.LastRegisteredAt = now;
        device.DeactivatedAt = null;
        device.DeactivationReason = null;

        if (installationId is not null)
        {
            foreach (var stale in await push.ActiveDevicesForInstallationAsync(installationId, ct))
            {
                if (stale.Id != device.Id)
                {
                    Deactivate(stale, "TokenReplaced", now);
                }
            }
        }

        var active = (await push.ActiveDevicesForCustomerAsync(customerId, ct))
            .Where(other => other.Id != device.Id && other.IsActive)
            .OrderByDescending(other => other.LastRegisteredAt)
            .ToList();
        foreach (var surplus in active.Skip(Math.Max(0, options.MaxDevicesPerCustomer - 1)))
        {
            Deactivate(surplus, "TooManyDevices", now);
        }

        await unitOfWork.SaveChangesAsync(ct);

        // Upcoming reminders planned before this phone existed now reach the app too.
        if (reminderPlanner is not null)
        {
            await reminderPlanner.PlanPushForCustomerAsync(customerId, ct);
            await unitOfWork.SaveChangesAsync(ct);
        }

        return await GetPreferencesAsync(customerId, ct);
    }

    public async Task DeactivateAllDevicesAsync(Guid customerId, string reason, CancellationToken ct = default)
    {
        var now = timeProvider.GetUtcNow();
        foreach (var device in await push.ActiveDevicesForCustomerAsync(customerId, ct))
        {
            Deactivate(device, reason, now);
        }

        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task UnregisterDeviceAsync(Guid customerId, UnregisterPushDeviceRequest request, CancellationToken ct = default)
    {
        var token = request.Token?.Trim();
        if (!PushRules.IsValidToken(token))
        {
            var errors = new ValidationErrorBuilder();
            errors.Add("token", "This is not an Expo push token.");
            errors.ThrowIfInvalid();
        }

        var reason = request.Reason is not null && UnregisterReasons.Contains(request.Reason) ? request.Reason : "SignedOut";
        var device = await push.FindDeviceByTokenAsync(token!, ct);

        // Someone else's or an unknown token: nothing to do, and nothing revealed.
        if (device is null || device.CustomerId != customerId || !device.IsActive)
        {
            return;
        }

        Deactivate(device, reason, timeProvider.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<PushPreferencesDto> GetPreferencesAsync(Guid customerId, CancellationToken ct = default)
    {
        var preferences = await push.GetPreferencesAsync(customerId, ct) ?? CustomerPushPreferences.Defaults(customerId);
        var devices = await push.ActiveDevicesForCustomerAsync(customerId, ct);

        return new PushPreferencesDto(
            preferences.PromotionsEnabled,
            preferences.AppointmentsEnabled,
            preferences.EngagementEnabled,
            devices.Any(device => device.IsActive));
    }

    public async Task<PushPreferencesDto> UpdatePreferencesAsync(
        Guid customerId,
        UpdatePushPreferencesRequest request,
        CancellationToken ct = default)
    {
        var preferences = await push.GetPreferencesAsync(customerId, ct);
        if (preferences is null)
        {
            preferences = CustomerPushPreferences.Defaults(customerId);
            preferences.Id = Guid.NewGuid();
            push.AddPreferences(preferences);
        }

        preferences.PromotionsEnabled = request.Promotions ?? preferences.PromotionsEnabled;
        preferences.AppointmentsEnabled = request.Appointments ?? preferences.AppointmentsEnabled;
        preferences.EngagementEnabled = request.Engagement ?? preferences.EngagementEnabled;

        await unitOfWork.SaveChangesAsync(ct);
        return await GetPreferencesAsync(customerId, ct);
    }

    public async Task MarkOpenedAsync(Guid customerId, PushOpenedRequest request, CancellationToken ct = default)
    {
        if (request.DeliveryId is not { } deliveryId)
        {
            return;
        }

        var delivery = await push.GetDeliveryAsync(deliveryId, ct);
        if (delivery is null || delivery.CustomerId != customerId || delivery.OpenedAt is not null)
        {
            return;
        }

        delivery.OpenedAt = timeProvider.GetUtcNow();
        await unitOfWork.SaveChangesAsync(ct);
    }

    internal static void Deactivate(PushDevice device, string reason, DateTimeOffset now)
    {
        device.IsActive = false;
        device.DeactivatedAt = now;
        device.DeactivationReason = reason;
    }
}
