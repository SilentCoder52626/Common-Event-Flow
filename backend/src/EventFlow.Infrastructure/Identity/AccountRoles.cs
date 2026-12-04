using EventFlow.Domain.Identity;
using EventFlow.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.Infrastructure.Identity;

/// <summary>
/// Reads and replaces accounts' platform roles straight on the context, so a role change, its
/// audit entry and anything else in the same unit of work are saved together.
/// </summary>
internal static class AccountRoles
{
    /// <summary>Each account's one role (User for an account with none).</summary>
    public static async Task<Dictionary<Guid, string>> PrimaryAsync(
        AppDbContext db, IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        var held = await (from ur in db.UserRoles.AsNoTracking()
                          join r in db.Roles on ur.RoleId equals r.Id
                          where userIds.Contains(ur.UserId)
                          select new { ur.UserId, r.Name })
            .ToListAsync(cancellationToken);
        var byUser = held.GroupBy(x => x.UserId).ToDictionary(g => g.Key, g => PlatformRoles.Primary(g.Select(x => x.Name!)));
        return userIds.Distinct().ToDictionary(id => id, id => byUser.GetValueOrDefault(id) ?? PlatformRoles.User);
    }

    public static async Task<string> PrimaryAsync(AppDbContext db, Guid userId, CancellationToken cancellationToken) =>
        (await PrimaryAsync(db, [userId], cancellationToken))[userId];

    /// <summary>Stages the account holding exactly <paramref name="role"/>; the caller saves.</summary>
    public static async Task ReplaceAsync(AppDbContext db, Guid userId, string role, CancellationToken cancellationToken)
    {
        var roleId = await db.Roles.Where(r => r.Name == role).Select(r => r.Id).SingleAsync(cancellationToken);
        var current = await db.UserRoles.Where(ur => ur.UserId == userId).ToListAsync(cancellationToken);
        db.UserRoles.RemoveRange(current.Where(ur => ur.RoleId != roleId));
        if (current.All(ur => ur.RoleId != roleId))
        {
            db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = userId, RoleId = roleId });
        }
    }
}
