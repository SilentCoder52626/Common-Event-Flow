using System.Security.Claims;
using EventFlow.Application.Common;
using EventFlow.Infrastructure.Identity.Tokens;

namespace EventFlow.Api.Infrastructure.Identity;

/// <summary>Reads the user ID from the authenticated principal (the JWT <c>sub</c> claim).</summary>
public sealed class HttpCurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public HttpCurrentUser(IHttpContextAccessor httpContextAccessor) => _httpContextAccessor = httpContextAccessor;

    public Guid? UserId => ReadGuid(JwtClaims.Subject, ClaimTypes.NameIdentifier);

    public Guid? SessionId => ReadGuid(JwtClaims.SessionId);

    private Guid? ReadGuid(params string[] claimTypes)
    {
        var principal = _httpContextAccessor.HttpContext?.User;
        if (principal?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var raw = claimTypes.Select(principal.FindFirstValue).FirstOrDefault(v => v is not null);
        return Guid.TryParse(raw, out var id) ? id : null;
    }
}
