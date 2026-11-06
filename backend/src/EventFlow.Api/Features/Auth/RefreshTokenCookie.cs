using EventFlow.Application.Identity;

namespace EventFlow.Api.Features.Auth;

/// <summary>
/// The refresh token travels only in this cookie: HttpOnly (scripts cannot read it), SameSite=Strict
/// (other sites cannot make the browser send it) and scoped to the auth endpoints (other API calls
/// never carry it).
/// </summary>
public static class RefreshTokenCookie
{
    public const string Name = "eventflow_refresh";
    public const string Path = "/api/v1/auth";

    public static CookieOptions CreateOptions(DateTimeOffset expiresAtUtc, bool secure) => new()
    {
        HttpOnly = true,
        Secure = secure,
        SameSite = SameSiteMode.Strict,
        Path = Path,
        Expires = expiresAtUtc,
        IsEssential = true, // required for sign-in; not subject to consent banners
    };

    public static void Write(HttpResponse response, IssuedRefreshToken token, bool secure) =>
        response.Cookies.Append(Name, token.Token, CreateOptions(token.ExpiresAtUtc, secure));

    public static void Clear(HttpResponse response, bool secure) =>
        response.Cookies.Delete(Name, CreateOptions(DateTimeOffset.UnixEpoch, secure));

    public static string? Read(HttpRequest request) =>
        request.Cookies.TryGetValue(Name, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;
}
