using System.Security.Claims;
using EventFlow.Application.Common;

namespace EventFlow.Api.Infrastructure.Identity;

/// <summary>Reads the user ID from the authenticated principal (the JWT <c>sub</c> claim, from Phase 1.1).</summary>
public sealed class HttpCurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public HttpCurrentUser(IHttpContextAccessor httpContextAccessor) => _httpContextAccessor = httpContextAccessor;

    public Guid? UserId
    {
        get
        {
            var principal = _httpContextAccessor.HttpContext?.User;
            if (principal?.Identity?.IsAuthenticated != true)
            {
                return null;
            }

            var raw = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
            return Guid.TryParse(raw, out var id) ? id : null;
        }
    }
}
