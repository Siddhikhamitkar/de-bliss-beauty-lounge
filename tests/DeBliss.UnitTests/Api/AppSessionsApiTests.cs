using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using DeBliss.Api.Controllers;
using DeBliss.Application.Identity;
using DeBliss.Domain.Customers;
using DeBliss.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace DeBliss.UnitTests.Api;

/// <summary>
/// Long-lived customer-app sign-ins: opening one after sign-in, trading the
/// refresh token for a working access token (rotating it each time), the short
/// retry window, replay detection, sign-out, the 90-day limit, and every account
/// change that must end the session (password reset, deletion, team accounts).
/// </summary>
public sealed class AppSessionsApiTests : ApiTestBase
{
    private const string Password = "Test#Customer123";

    [Fact]
    public async Task A_customer_opens_an_app_session_and_renews_it_into_a_working_access_token()
    {
        var (session, user) = await ActivateCustomerAsync("+971 50 610 0001", Password);
        var started = await StartAsync(session);

        Assert.False(string.IsNullOrWhiteSpace(started.RefreshToken));
        Assert.True(started.RefreshTokenExpiresAt > DateTimeOffset.UtcNow.AddDays(89));

        using var anonymous = AnonymousClient;
        var renewed = await RefreshAsync(anonymous, started.RefreshToken);

        Assert.NotEqual(started.RefreshToken, renewed.RefreshToken);
        Assert.Equal(user.Id, renewed.User.Id);

        using var app = AnonymousClient;
        app.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", renewed.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await app.GetAsync("/api/customer/me")).StatusCode);

        // Only hashes are stored.
        await using var db = Factory.Database.CreateContext();
        Assert.False(await db.AppSessions.AnyAsync(row => row.TokenHash == started.RefreshToken));
        session.Dispose();
    }

    [Fact]
    public async Task A_renewed_token_keeps_renewing_and_extends_the_session()
    {
        var (session, _) = await ActivateCustomerAsync("+971 50 610 0002", Password);
        var token = (await StartAsync(session)).RefreshToken;

        using var anonymous = AnonymousClient;
        for (var i = 0; i < 3; i++)
        {
            token = (await RefreshAsync(anonymous, token)).RefreshToken;
        }

        await using var db = Factory.Database.CreateContext();
        var rows = await db.AppSessions.ToListAsync();
        Assert.Equal(4, rows.Count);
        Assert.Single(rows, row => row.EndedAt == null);
        Assert.Single(rows.Select(row => row.FamilyId).Distinct());
        session.Dispose();
    }

    [Fact]
    public async Task A_just_used_token_is_accepted_again_inside_the_retry_window()
    {
        var (session, _) = await ActivateCustomerAsync("+971 50 610 0003", Password);
        var first = (await StartAsync(session)).RefreshToken;

        using var anonymous = AnonymousClient;
        var second = await RefreshAsync(anonymous, first);

        // The app lost the answer and retries with the old token.
        var retried = await RefreshAsync(anonymous, first);

        Assert.Equal(HttpStatusCode.OK, (await PostRefreshAsync(anonymous, second.RefreshToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostRefreshAsync(anonymous, retried.RefreshToken)).StatusCode);
        session.Dispose();
    }

    [Fact]
    public async Task Replaying_a_used_token_after_the_retry_window_ends_the_whole_sign_in()
    {
        var (session, _) = await ActivateCustomerAsync("+971 50 610 0004", Password);
        var first = (await StartAsync(session)).RefreshToken;

        using var anonymous = AnonymousClient;
        var current = (await RefreshAsync(anonymous, first)).RefreshToken;

        await AgeEndedSessionsAsync(AppSessionService.RetryGrace + TimeSpan.FromMinutes(1));

        Assert.Equal(HttpStatusCode.Unauthorized, (await PostRefreshAsync(anonymous, first)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostRefreshAsync(anonymous, current)).StatusCode);

        await using var db = Factory.Database.CreateContext();
        Assert.Contains(await db.AppSessions.ToListAsync(), row => row.EndReason == AppSessionEndReasons.ReuseDetected);
        session.Dispose();
    }

    [Fact]
    public async Task Signing_out_ends_the_app_session()
    {
        var (session, _) = await ActivateCustomerAsync("+971 50 610 0005", Password);
        var token = (await StartAsync(session)).RefreshToken;

        using var anonymous = AnonymousClient;
        var end = await anonymous.PostAsJsonAsync("/api/auth/app-sessions/end", new { refreshToken = token });

        Assert.Equal(HttpStatusCode.NoContent, end.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostRefreshAsync(anonymous, token)).StatusCode);

        // Ending an unknown token is quietly accepted.
        Assert.Equal(HttpStatusCode.NoContent,
            (await anonymous.PostAsJsonAsync("/api/auth/app-sessions/end", new { refreshToken = "not-a-token" })).StatusCode);
        session.Dispose();
    }

    [Fact]
    public async Task A_session_unused_for_ninety_days_has_expired()
    {
        var (session, _) = await ActivateCustomerAsync("+971 50 610 0006", Password);
        var token = (await StartAsync(session)).RefreshToken;

        await using (var db = Factory.Database.CreateContext())
        {
            var row = await db.AppSessions.SingleAsync();
            row.ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        }

        using var anonymous = AnonymousClient;
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostRefreshAsync(anonymous, token)).StatusCode);
        session.Dispose();
    }

    [Fact]
    public async Task A_password_reset_ends_the_app_session()
    {
        var (session, _) = await ActivateCustomerAsync("+971 50 610 0007", Password);
        var token = (await StartAsync(session)).RefreshToken;

        using var client = AnonymousClient;
        (await client.PostAsJsonAsync("/api/public/customer-auth/otp",
            new { phoneNumber = "+971 50 610 0007", purpose = "password-reset" })).EnsureSuccessStatusCode();
        var code = Factory.Otp.LastCodeFor(MobileNumber.Normalize("+971 50 610 0007")!);
        var verify = await client.PostAsJsonAsync("/api/public/customer-auth/otp/verify",
            new { phoneNumber = "+971 50 610 0007", purpose = "password-reset", code });
        var verified = await ReadAsync<DeBliss.Application.Identity.Dtos.CustomerCodeVerifiedDto>(verify);
        (await client.PostAsJsonAsync("/api/public/customer-auth/password/reset",
            new { verified.VerificationToken, password = "Brand#NewPass456" })).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Unauthorized, (await PostRefreshAsync(client, token)).StatusCode);
        session.Dispose();
    }

    [Fact]
    public async Task Deleting_the_account_ends_the_app_session()
    {
        var (session, _) = await ActivateCustomerAsync("+971 50 610 0008", Password);
        var token = (await StartAsync(session)).RefreshToken;

        (await session.PostAsJsonAsync("/api/customer/me/delete-account", new { password = Password })).EnsureSuccessStatusCode();

        using var anonymous = AnonymousClient;
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostRefreshAsync(anonymous, token)).StatusCode);
        session.Dispose();
    }

    [Fact]
    public async Task Team_accounts_and_anonymous_callers_cannot_open_an_app_session()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await Client.PostAsync("/api/auth/app-sessions", null)).StatusCode);

        using var anonymous = AnonymousClient;
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/api/auth/app-sessions", null)).StatusCode);
    }

    [Fact]
    public async Task Unknown_or_malformed_refresh_tokens_are_refused()
    {
        using var anonymous = AnonymousClient;

        Assert.Equal(HttpStatusCode.Unauthorized, (await PostRefreshAsync(anonymous, "made-up-token")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostRefreshAsync(anonymous, "")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostRefreshAsync(anonymous, new string('a', 500))).StatusCode);
    }

    private static async Task<AppSessionStartedDto> StartAsync(HttpClient signedIn)
    {
        var response = await signedIn.PostAsync("/api/auth/app-sessions", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadAsync<AppSessionStartedDto>(response);
    }

    private static async Task<AppSessionRenewedDto> RefreshAsync(HttpClient client, string refreshToken)
    {
        var response = await PostRefreshAsync(client, refreshToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadAsync<AppSessionRenewedDto>(response);
    }

    private static Task<HttpResponseMessage> PostRefreshAsync(HttpClient client, string refreshToken) =>
        client.PostAsJsonAsync("/api/auth/app-sessions/refresh", new { refreshToken });

    private async Task AgeEndedSessionsAsync(TimeSpan by)
    {
        await using var db = Factory.Database.CreateContext();
        foreach (var row in await db.AppSessions.Where(row => row.EndedAt != null).ToListAsync())
        {
            row.EndedAt = row.EndedAt!.Value - by;
        }

        await db.SaveChangesAsync();
    }
}
