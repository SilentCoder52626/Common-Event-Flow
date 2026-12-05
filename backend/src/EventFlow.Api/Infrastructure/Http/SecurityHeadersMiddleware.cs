namespace EventFlow.Api.Infrastructure.Http;

/// <summary>
/// Defensive headers on every API response (PRD §10, OWASP secure headers). The API serves JSON,
/// files and redirects, never pages to render, so its content policy allows nothing: a response
/// that a browser somehow treats as a document can run no script, load nothing and cannot be framed.
/// The interactive API docs (development only) get the looser policy their page needs.
/// HSTS is added separately (UseHsts) outside development.
/// </summary>
public sealed class SecurityHeadersMiddleware
{
    public const string ApiContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";

    public const string DocsContentSecurityPolicy =
        "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; " +
        "frame-ancestors 'none'; base-uri 'none'; form-action 'self'";

    private readonly RequestDelegate _next;

    public SecurityHeadersMiddleware(RequestDelegate next) => _next = next;

    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            var docs = context.Request.Path.StartsWithSegments("/swagger");
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Cross-Origin-Opener-Policy"] = "same-origin";
            headers["Cross-Origin-Resource-Policy"] = "same-site";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
            headers.ContentSecurityPolicy = docs ? DocsContentSecurityPolicy : ApiContentSecurityPolicy;
            // Account data must not sit in shared or browser caches; responses that are safe to
            // cache (event images) say so themselves.
            if (!headers.ContainsKey("Cache-Control"))
            {
                headers.CacheControl = "no-store";
            }
            return Task.CompletedTask;
        });
        return _next(context);
    }
}
