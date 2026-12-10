namespace DeBliss.Application.Notifications.Push.Ports;

public sealed record ExpoPushMessage(
    string To,
    string Title,
    string Body,
    IReadOnlyDictionary<string, string> Data,
    string? ImageUrl,
    string ChannelId);

public sealed record ExpoTicket(bool Ok, string? Id, string? ErrorCode, string? Message);

public enum ExpoSendOutcome
{
    /// <summary>Expo answered with one ticket per message.</summary>
    Tickets = 0,

    /// <summary>Expo answered with an error for the whole request: nothing was sent, a retry is safe.</summary>
    Rejected = 1,

    /// <summary>No answer (timeout, dropped connection): the messages may or may not have gone out.</summary>
    Ambiguous = 2
}

public sealed record ExpoSendResult(ExpoSendOutcome Outcome, IReadOnlyList<ExpoTicket> Tickets, string? Error)
{
    public static ExpoSendResult FromTickets(IReadOnlyList<ExpoTicket> tickets) => new(ExpoSendOutcome.Tickets, tickets, null);
    public static ExpoSendResult Rejected(string error) => new(ExpoSendOutcome.Rejected, [], error);
    public static ExpoSendResult Ambiguous(string error) => new(ExpoSendOutcome.Ambiguous, [], error);
}

public sealed record ExpoReceipt(bool Ok, string? ErrorCode, string? Message);

/// <summary>The Expo Push Service. The only place that talks to Expo; the access token never leaves the server.</summary>
public interface IExpoPushClient
{
    /// <summary>At most 100 messages per call, as Expo requires.</summary>
    Task<ExpoSendResult> SendAsync(IReadOnlyList<ExpoPushMessage> messages, CancellationToken ct = default);

    /// <summary>Receipts for up to 1000 ticket ids. Ids Expo does not know yet are left out. Throws when Expo cannot be reached.</summary>
    Task<IReadOnlyDictionary<string, ExpoReceipt>> GetReceiptsAsync(IReadOnlyList<string> ticketIds, CancellationToken ct = default);
}
