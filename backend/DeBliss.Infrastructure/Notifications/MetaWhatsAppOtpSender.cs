using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DeBliss.Application.Identity.Ports;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace DeBliss.Infrastructure.Notifications;

/// <summary>
/// Settings for customer codes over WhatsApp (Meta Cloud API), read from
/// <c>CustomerOtp:WhatsApp</c>. The access token is a permanent system-user token
/// with <c>whatsapp_business_messaging</c>; it comes only from configuration or the
/// environment (<c>CustomerOtp__WhatsApp__AccessToken</c>), never from code, and is
/// never logged.
/// </summary>
public sealed class MetaWhatsAppOtpOptions
{
    public const string DefaultApiVersion = "v23.0";

    /// <summary>The sending number's "Phone number ID" from the app's WhatsApp API Setup page.</summary>
    public string? PhoneNumberId { get; init; }

    public string? AccessToken { get; init; }

    /// <summary>An approved template of category Authentication with a "Copy code" button.</summary>
    public string? TemplateName { get; init; }

    /// <summary>The template's language code exactly as WhatsApp Manager lists it (en, en_US, ...).</summary>
    public string TemplateLanguage { get; init; } = "en";

    public string ApiVersion { get; init; } = DefaultApiVersion;

    public static MetaWhatsAppOtpOptions FromSection(IConfigurationSection section) => new()
    {
        PhoneNumberId = section["PhoneNumberId"]?.Trim(),
        AccessToken = section["AccessToken"]?.Trim(),
        TemplateName = section["TemplateName"]?.Trim(),
        TemplateLanguage = section["TemplateLanguage"]?.Trim() is { Length: > 0 } language ? language : "en",
        ApiVersion = section["ApiVersion"]?.Trim() is { Length: > 0 } version ? version : DefaultApiVersion,
    };
}

/// <summary>
/// Sends the code as a WhatsApp authentication template through Meta's Cloud API.
/// A business may only start a WhatsApp chat with an approved template, so the
/// free-text message is not used: the template supplies the wording ("123456 is
/// your verification code...") and the code fills its body and its copy-code button.
/// </summary>
public sealed class MetaWhatsAppOtpSender : ICustomerOtpSender
{
    private readonly MetaWhatsAppOtpOptions _options;
    private readonly ILogger<MetaWhatsAppOtpSender> _logger;
    private readonly HttpClient _http;

    public MetaWhatsAppOtpSender(
        MetaWhatsAppOtpOptions options,
        ILogger<MetaWhatsAppOtpSender> logger,
        HttpMessageHandler? handler = null)
    {
        _options = options;
        _logger = logger;
        _http = new HttpClient(handler ?? new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        })
        {
            Timeout = TimeSpan.FromSeconds(30),
        };
    }

    public async Task SendAsync(string phoneNumber, string code, string message, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.PhoneNumberId)
            || string.IsNullOrWhiteSpace(_options.AccessToken)
            || string.IsNullOrWhiteSpace(_options.TemplateName))
        {
            throw new InvalidOperationException(
                "WhatsApp customer codes need CustomerOtp:WhatsApp:PhoneNumberId, " +
                "CustomerOtp:WhatsApp:AccessToken and CustomerOtp:WhatsApp:TemplateName.");
        }

        var uri = new Uri(
            $"https://graph.facebook.com/{Uri.EscapeDataString(_options.ApiVersion)}/" +
            $"{Uri.EscapeDataString(_options.PhoneNumberId)}/messages");

        using var request = new HttpRequestMessage(HttpMethod.Post, uri)
        {
            Content = JsonContent.Create(BuildPayload(phoneNumber, code, _options)),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.AccessToken);

        using var response = await _http.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"WhatsApp did not accept the customer code ({(int)response.StatusCode}): {DescribeError(body)}");
        }

        _logger.LogInformation("Customer code sent by WhatsApp ({MessageId}).", MessageId(body) ?? "no id");
    }

    /// <summary>The Cloud API request for an authentication template with a copy-code button.</summary>
    private static object BuildPayload(string phoneNumber, string code, MetaWhatsAppOtpOptions options) => new
    {
        messaging_product = "whatsapp",
        recipient_type = "individual",
        // The Cloud API takes the number with its country code and no "+".
        to = phoneNumber.TrimStart('+'),
        type = "template",
        template = new
        {
            name = options.TemplateName,
            language = new { code = options.TemplateLanguage },
            components = new object[]
            {
                new
                {
                    type = "body",
                    parameters = new[] { new { type = "text", text = code } },
                },
                new
                {
                    type = "button",
                    sub_type = "url",
                    index = "0",
                    parameters = new[] { new { type = "text", text = code } },
                },
            },
        },
    };

    /// <summary>Meta's error code and message, without echoing anything we sent.</summary>
    private static string DescribeError(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("error", out var error))
            {
                var code = error.TryGetProperty("code", out var c) ? c.ToString() : "?";
                var text = error.TryGetProperty("message", out var m) ? m.GetString() : null;
                return $"error {code}: {text ?? "no message"}";
            }
        }
        catch (JsonException)
        {
        }

        return "no error details";
    }

    private static string? MessageId(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("messages", out var messages)
                && messages.ValueKind == JsonValueKind.Array
                && messages.GetArrayLength() > 0
                && messages[0].TryGetProperty("id", out var id))
            {
                return id.GetString();
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }
}
