namespace DeBliss.Application.Notifications.Push;

/// <summary>Push settings from the 'Push' configuration section. The Expo access token lives only in the infrastructure client.</summary>
public sealed class PushOptions
{
    /// <summary>
    /// Whether this process sends. Off unless configured (Azure: Push__DispatchEnabled=true),
    /// so a local API pointed at a shared database never sends to real phones.
    /// </summary>
    public bool DispatchEnabled { get; init; }

    public int DispatchIntervalSeconds { get; init; } = 20;

    /// <summary>The largest audience one notification may reach.</summary>
    public int MaxAudienceDevices { get; init; } = 50_000;

    /// <summary>Active devices kept per customer; the oldest are retired beyond this.</summary>
    public int MaxDevicesPerCustomer { get; init; } = 10;

    /// <summary>How long after sending Expo receipts are fetched.</summary>
    public TimeSpan ReceiptDelay { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>After this, a missing receipt is no longer looked for.</summary>
    public TimeSpan ReceiptGiveUp { get; init; } = TimeSpan.FromHours(24);

    /// <summary>Attempts for a batch Expo rejected as a whole (nothing sent).</summary>
    public int MaxAttempts { get; init; } = 3;
}
