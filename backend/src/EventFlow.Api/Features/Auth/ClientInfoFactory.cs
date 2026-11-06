using EventFlow.Application.Identity;

namespace EventFlow.Api.Features.Auth;

public static class ClientInfoFactory
{
    /// <summary>
    /// Device details shown in the session list. The IP is the direct peer; behind a reverse proxy,
    /// forwarded headers must be configured (Phase 10.5) for this to be the client's address.
    /// </summary>
    public static ClientInfo From(HttpContext context) => new(
        context.Request.Headers.UserAgent.ToString(),
        context.Connection.RemoteIpAddress?.ToString());
}
