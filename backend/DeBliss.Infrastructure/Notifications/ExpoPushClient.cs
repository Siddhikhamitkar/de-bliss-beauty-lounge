using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using DeBliss.Application.Notifications.Push.Ports;

namespace DeBliss.Infrastructure.Notifications;

/// <summary>
/// The Expo Push Service over HTTPS. The optional access token (Expo
/// "enhanced push security") comes from configuration <c>Push:ExpoAccessToken</c>
/// and is never logged or sent anywhere but Expo.
/// </summary>
public sealed class ExpoPushClient : IExpoPushClient
{
    private static readonly Uri SendUri = new("https://exp.host/--/api/v2/push/send");
    private static readonly Uri ReceiptsUri = new("https://exp.host/--/api/v2/push/getReceipts");

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly HttpClient _http;
    private readonly string? _accessToken;

    public ExpoPushClient(string? accessToken, HttpMessageHandler? handler = null)
    {
        _accessToken = string.IsNullOrWhiteSpace(accessToken) ? null : accessToken.Trim();
        _http = new HttpClient(handler ?? new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        })
        {
            Timeout = TimeSpan.FromSeconds(30),
        };
    }

    public async Task<ExpoSendResult> SendAsync(IReadOnlyList<ExpoPushMessage> messages, CancellationToken ct = default)
    {
        if (messages.Count == 0)
        {
            return ExpoSendResult.FromTickets([]);
        }

        var payload = messages.Select(message => new SendPayload(
            message.To,
            message.Title,
            message.Body,
            message.Data,
            "default",
            message.ChannelId,
            "high",
            message.ImageUrl is null ? null : true,
            message.ImageUrl is null ? null : new RichContent(message.ImageUrl))).ToList();

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(Request(SendUri, payload), ct);
        }
        catch (HttpRequestException exception) when (exception.HttpRequestError
            is HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError or HttpRequestError.SecureConnectionError)
        {
            // Never reached Expo: nothing was sent.
            return ExpoSendResult.Rejected($"Expo could not be reached ({exception.HttpRequestError}).");
        }
        catch (HttpRequestException exception)
        {
            return ExpoSendResult.Ambiguous($"The connection to Expo failed mid-request ({exception.HttpRequestError}).");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return ExpoSendResult.Ambiguous("Expo did not answer in time.");
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                // Expo refused the whole request (429, 5xx, invalid request): nothing was sent.
                return ExpoSendResult.Rejected($"Expo answered {(int)response.StatusCode}.");
            }

            SendResponse? body;
            try
            {
                body = await response.Content.ReadFromJsonAsync<SendResponse>(Json, ct);
            }
            catch (JsonException)
            {
                return ExpoSendResult.Ambiguous("Expo's answer could not be read.");
            }

            var tickets = (body?.Data ?? [])
                .Select(ticket => new ExpoTicket(
                    ticket.Status == "ok",
                    ticket.Id,
                    ticket.Status == "ok" ? null : ticket.Details?.Error ?? "Error",
                    ticket.Message))
                .ToList();

            return ExpoSendResult.FromTickets(tickets);
        }
    }

    public async Task<IReadOnlyDictionary<string, ExpoReceipt>> GetReceiptsAsync(IReadOnlyList<string> ticketIds, CancellationToken ct = default)
    {
        if (ticketIds.Count == 0)
        {
            return new Dictionary<string, ExpoReceipt>();
        }

        using var response = await _http.SendAsync(Request(ReceiptsUri, new { ids = ticketIds }), ct);
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<ReceiptsResponse>(Json, ct);
        return (body?.Data ?? new Dictionary<string, TicketPayload>())
            .ToDictionary(
                pair => pair.Key,
                pair => new ExpoReceipt(
                    pair.Value.Status == "ok",
                    pair.Value.Status == "ok" ? null : pair.Value.Details?.Error ?? "Error",
                    pair.Value.Message));
    }

    private HttpRequestMessage Request<T>(Uri uri, T payload)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, uri)
        {
            Content = JsonContent.Create(payload, options: Json),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (_accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
        }

        return request;
    }

    private sealed record SendPayload(
        string To,
        string Title,
        string Body,
        IReadOnlyDictionary<string, string> Data,
        string Sound,
        string ChannelId,
        string Priority,
        bool? MutableContent,
        RichContent? RichContent);

    private sealed record RichContent(string Image);

    private sealed record SendResponse(List<TicketPayload>? Data);

    private sealed record ReceiptsResponse(Dictionary<string, TicketPayload>? Data);

    private sealed record TicketPayload(string? Status, string? Id, string? Message, TicketDetails? Details);

    private sealed record TicketDetails(string? Error);
}
