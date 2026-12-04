using EventFlow.Domain.Identity;
using EventFlow.Infrastructure.Identity;
using EventFlow.Infrastructure.Identity.Tokens;
using EventFlow.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.Infrastructure.Authorization;

/// <summary>The caller must hold one of <paramref name="Roles"/> now, in the database, on an active account.</summary>
public sealed record PlatformRoleRequirement(params string[] Roles) : IAuthorizationRequirement;

/// <summary>
/// Checks platform roles against the database rather than the access token, so a demotion or a
/// suspension takes effect on the very next request instead of when the token expires. Admin
/// traffic is light; one small query per request is the price.
/// </summary>
public sealed class PlatformRoleHandler : AuthorizationHandler<PlatformRoleRequirement>
{
    private readonly AppDbContext _db;

    public PlatformRoleHandler(AppDbContext db) => _db = db;

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PlatformRoleRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true
            || !Guid.TryParse(context.User.FindFirst(JwtClaims.Subject)?.Value, out var userId))
        {
            return;
        }
        var active = await _db.Users.AsNoTracking().AnyAsync(u => u.Id == userId && u.Status == UserStatus.Active);
        if (active && requirement.Roles.Contains(await AccountRoles.PrimaryAsync(_db, userId, CancellationToken.None), StringComparer.Ordinal))
        {
            context.Succeed(requirement);
        }
    }
}
