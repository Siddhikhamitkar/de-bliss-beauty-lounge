using System.Net;
using System.Net.Http.Json;
using DeBliss.Api.Security;
using DeBliss.Application.Identity;
using Microsoft.EntityFrameworkCore;

namespace DeBliss.UnitTests.Api;

/// <summary>
/// "Keep me signed in" in the admin portal: the long-lived cookie, renewing from
/// it, and everything that must end or refuse it.
/// </summary>
public sealed class PortalSessionApiTests : ApiTestBase
{
    [Fact]
    public async Task Remembered_owner_renews_into_a_working_session()
    {
        using var browser = AnonymousClient;
        var signIn = await SignInAsync(browser, rememberMe: true);
        var setCookie = SetCookie(signIn, AuthToken.RefreshCookieName)!;

        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api/auth", setCookie, StringComparison.OrdinalIgnoreCase);

        // The 60-minute cookie is gone; only the long-lived one is left.
        var renewed = await RefreshAsync(browser, Pair(setCookie));
        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
        Assert.NotEqual(Pair(setCookie), Pair(SetCookie(renewed, AuthToken.RefreshCookieName)!));

        using var next = AnonymousClient;
        next.DefaultRequestHeaders.Add("Cookie", Pair(SetCookie(renewed, AuthToken.CookieName)!));
        Assert.Equal(HttpStatusCode.OK, (await next.GetAsync("/api/staff")).StatusCode);

        await using var db = Factory.Database.CreateContext();
        var open = await db.AppSessions.SingleAsync(row => row.EndedAt == null);
        Assert.InRange(open.ExpiresAt, DateTimeOffset.UtcNow.AddDays(29), DateTimeOffset.UtcNow.AddDays(31));
    }

    [Fact]
    public async Task Without_remember_me_no_long_lived_cookie_is_set()
    {
        using var browser = AnonymousClient;
        Assert.Null(SetCookie(await SignInAsync(browser, rememberMe: false), AuthToken.RefreshCookieName));
        Assert.Equal(HttpStatusCode.NoContent, (await browser.PostAsync("/api/auth/refresh", null)).StatusCode);
    }

    [Fact]
    public async Task Signing_out_ends_the_long_lived_sign_in()
    {
        using var browser = AnonymousClient;
        var cookie = Pair(SetCookie(await SignInAsync(browser, rememberMe: true), AuthToken.RefreshCookieName)!);

        using var logout = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        logout.Headers.Add("Cookie", cookie);
        Assert.Equal(HttpStatusCode.NoContent, (await browser.SendAsync(logout)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(browser, cookie)).StatusCode);
    }

    [Fact]
    public async Task A_deactivated_account_cannot_renew()
    {
        using var browser = AnonymousClient;
        var cookie = Pair(SetCookie(await SignInAsync(browser, rememberMe: true), AuthToken.RefreshCookieName)!);

        await using (var db = Factory.Database.CreateContext())
        {
            (await db.Users.SingleAsync(user => user.Email == DeBlissApiFactory.DefaultUserEmail)).IsActive = false;
            await db.SaveChangesAsync();
        }

        var refused = await RefreshAsync(browser, cookie);
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        Assert.Contains("expires=Thu, 01 Jan 1970", SetCookie(refused, AuthToken.RefreshCookieName)!);
    }

    [Fact]
    public async Task Customers_get_no_portal_cookie_and_portal_tokens_do_not_work_in_the_apps()
    {
        var (session, _) = await ActivateCustomerAsync("+971 50 610 0101", "Test#Customer123");
        session.Dispose();

        using var browser = AnonymousClient;
        var customer = await browser.PostAsJsonAsync(
            "/api/auth/login",
            new { phoneNumber = "+971 50 610 0101", password = "Test#Customer123", rememberMe = true });
        Assert.Equal(HttpStatusCode.OK, customer.StatusCode);
        Assert.Null(SetCookie(customer, AuthToken.RefreshCookieName));

        using var owner = AnonymousClient;
        var cookie = Pair(SetCookie(await SignInAsync(owner, rememberMe: true), AuthToken.RefreshCookieName)!);
        var refreshToken = Uri.UnescapeDataString(cookie[(cookie.IndexOf('=') + 1)..]);
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await owner.PostAsJsonAsync("/api/auth/app-sessions/refresh", new { refreshToken })).StatusCode);
    }

    private static async Task<HttpResponseMessage> SignInAsync(HttpClient client, bool rememberMe)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = DeBlissApiFactory.DefaultUserEmail,
            password = DeBlissApiFactory.DefaultUserPassword,
            rememberMe,
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return response;
    }

    private static async Task<HttpResponseMessage> RefreshAsync(HttpClient client, string cookie)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        request.Headers.Add("Cookie", cookie);
        return await client.SendAsync(request);
    }

    private static string? SetCookie(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.SingleOrDefault(value => value.StartsWith(name + "=", StringComparison.Ordinal))
            : null;

    private static string Pair(string setCookie) => setCookie.Split(';')[0];
}
