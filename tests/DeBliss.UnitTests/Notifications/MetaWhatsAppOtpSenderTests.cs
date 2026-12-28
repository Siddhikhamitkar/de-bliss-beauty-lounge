using System.Net;
using System.Text;
using System.Text.Json;
using DeBliss.Infrastructure.Notifications;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace DeBliss.UnitTests.Notifications;

public class MetaWhatsAppOtpSenderTests
{
    private static readonly MetaWhatsAppOtpOptions Options = new()
    {
        PhoneNumberId = "111222333",
        AccessToken = "test-token",
        TemplateName = "debliss_login_code",
        TemplateLanguage = "en",
    };

    [Fact]
    public async Task Sends_the_code_as_an_authentication_template_to_the_number_without_plus()
    {
        var handler = new StubHandler(HttpStatusCode.OK, """{"messages":[{"id":"wamid.1"}]}""");
        var sender = new MetaWhatsAppOtpSender(Options, NullLogger<MetaWhatsAppOtpSender>.Instance, handler);

        await sender.SendAsync("+971501234567", "482913", "482913 is your De Bliss code...", CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://graph.facebook.com/v23.0/111222333/messages", request.Uri);
        Assert.Equal("Bearer test-token", request.Authorization);

        using var json = JsonDocument.Parse(request.Body);
        var root = json.RootElement;
        Assert.Equal("whatsapp", root.GetProperty("messaging_product").GetString());
        Assert.Equal("971501234567", root.GetProperty("to").GetString());
        Assert.Equal("template", root.GetProperty("type").GetString());

        var template = root.GetProperty("template");
        Assert.Equal("debliss_login_code", template.GetProperty("name").GetString());
        Assert.Equal("en", template.GetProperty("language").GetProperty("code").GetString());

        var components = template.GetProperty("components");
        Assert.Equal("body", components[0].GetProperty("type").GetString());
        Assert.Equal("482913", components[0].GetProperty("parameters")[0].GetProperty("text").GetString());
        Assert.Equal("button", components[1].GetProperty("type").GetString());
        Assert.Equal("url", components[1].GetProperty("sub_type").GetString());
        Assert.Equal("0", components[1].GetProperty("index").GetString());
        Assert.Equal("482913", components[1].GetProperty("parameters")[0].GetProperty("text").GetString());

        // The free-text message is never sent: WhatsApp only allows the approved template.
        Assert.DoesNotContain("De Bliss code", request.Body);
    }

    [Fact]
    public async Task A_rejected_send_fails_with_Metas_error_but_not_the_token()
    {
        var handler = new StubHandler(
            HttpStatusCode.BadRequest,
            """{"error":{"message":"Template name does not exist in the translation","code":132001}}""");
        var sender = new MetaWhatsAppOtpSender(Options, NullLogger<MetaWhatsAppOtpSender>.Instance, handler);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sender.SendAsync("+971501234567", "482913", "text", CancellationToken.None));

        Assert.Contains("132001", exception.Message);
        Assert.Contains("Template name does not exist", exception.Message);
        Assert.DoesNotContain("test-token", exception.Message);
        Assert.DoesNotContain("482913", exception.Message);
    }

    [Fact]
    public async Task Missing_settings_fail_before_anything_is_sent()
    {
        var handler = new StubHandler(HttpStatusCode.OK, "{}");
        var sender = new MetaWhatsAppOtpSender(
            new MetaWhatsAppOtpOptions { PhoneNumberId = "111222333", TemplateName = "debliss_login_code" },
            NullLogger<MetaWhatsAppOtpSender>.Instance,
            handler);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sender.SendAsync("+971501234567", "482913", "text", CancellationToken.None));

        Assert.Contains("AccessToken", exception.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public void The_provider_setting_selects_WhatsApp_and_reads_its_section()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["CustomerOtp:Provider"] = "MetaWhatsApp",
                ["CustomerOtp:WhatsApp:PhoneNumberId"] = " 111222333 ",
                ["CustomerOtp:WhatsApp:AccessToken"] = "test-token",
                ["CustomerOtp:WhatsApp:TemplateName"] = "debliss_login_code",
                ["CustomerOtp:WhatsApp:TemplateLanguage"] = "en_US",
            })
            .Build();

        var options = CustomerOtpSenderOptions.FromConfiguration(configuration);

        Assert.Equal("111222333", options.WhatsApp.PhoneNumberId);
        Assert.Equal("en_US", options.WhatsApp.TemplateLanguage);
        Assert.Equal(MetaWhatsAppOtpOptions.DefaultApiVersion, options.WhatsApp.ApiVersion);
        Assert.IsType<MetaWhatsAppOtpSender>(options.CreateSender(NullLoggerFactory.Instance));
    }

    private sealed class StubHandler(HttpStatusCode status, string responseBody) : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Uri, string? Authorization, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.Method, request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(), body));

            return new HttpResponseMessage(status)
            {
                Content = new StringContent(responseBody, Encoding.UTF8, "application/json"),
            };
        }
    }
}
