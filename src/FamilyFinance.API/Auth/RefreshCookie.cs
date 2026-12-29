namespace FamilyFinance.API.Auth;

public static class RefreshCookie
{
    public const string Name = "ff_refresh";

    public static void Set(HttpResponse response, string token, bool secure)
    {
        response.Cookies.Append(Name, token, new CookieOptions
        {
            HttpOnly = true,
            Secure = secure,
            SameSite = SameSiteMode.Lax,
            Path = "/api/auth",
            Expires = DateTimeOffset.UtcNow.AddDays(14)
        });
    }

    public static void Clear(HttpResponse response, bool secure)
    {
        response.Cookies.Delete(Name, new CookieOptions
        {
            HttpOnly = true,
            Secure = secure,
            SameSite = SameSiteMode.Lax,
            Path = "/api/auth"
        });
    }
}
