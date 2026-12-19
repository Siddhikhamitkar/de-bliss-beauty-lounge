namespace DeBliss.Api.Security;

/// <summary>Writes and clears the session cookie the same way on every sign-in path.</summary>
public static class AuthCookie
{
    public static void Append(HttpResponse response, string token)
    {
        response.Cookies.Append(AuthToken.CookieName, token, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            MaxAge = AuthToken.Lifetime,
        });
    }

    public static void AppendRefresh(HttpResponse response, string refreshToken, DateTimeOffset expiresAt)
    {
        response.Cookies.Append(AuthToken.RefreshCookieName, refreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = AuthToken.RefreshCookiePath,
            Expires = expiresAt,
        });
    }

    public static void ClearRefresh(HttpResponse response)
    {
        response.Cookies.Delete(AuthToken.RefreshCookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = AuthToken.RefreshCookiePath,
        });
    }

    public static void Clear(HttpResponse response)
    {
        response.Cookies.Delete(AuthToken.CookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = "/",
        });
    }
}
