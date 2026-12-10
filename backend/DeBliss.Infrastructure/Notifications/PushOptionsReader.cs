using System.Globalization;
using DeBliss.Application.Notifications.Push;
using Microsoft.Extensions.Configuration;

namespace DeBliss.Infrastructure.Notifications;

/// <summary>Reads the 'Push' configuration section, keeping the defaults for anything not set.</summary>
public static class PushOptionsReader
{
    public static PushOptions Read(IConfiguration configuration)
    {
        var defaults = new PushOptions();
        return new PushOptions
        {
            DispatchEnabled = Bool(configuration["Push:DispatchEnabled"]) ?? defaults.DispatchEnabled,
            DispatchIntervalSeconds = Int(configuration["Push:DispatchIntervalSeconds"]) ?? defaults.DispatchIntervalSeconds,
            MaxAudienceDevices = Int(configuration["Push:MaxAudienceDevices"]) ?? defaults.MaxAudienceDevices,
            MaxDevicesPerCustomer = Int(configuration["Push:MaxDevicesPerCustomer"]) ?? defaults.MaxDevicesPerCustomer,
        };
    }

    private static bool? Bool(string? value) => bool.TryParse(value, out var parsed) ? parsed : null;

    private static int? Int(string? value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) && parsed > 0 ? parsed : null;
}
