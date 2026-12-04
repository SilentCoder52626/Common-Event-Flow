using EventFlow.Application.Common;
using EventFlow.Application.Identity;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Identity;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Identity;

/// <summary>Role changes by operators (CLI and seeder): any role, any account, no reason asked.</summary>
public sealed class PlatformRoleService : IRoleAdministration
{
    private readonly AppDbContext _db;
    private readonly IAuditTrail _audit;
    private readonly ILogger<PlatformRoleService> _logger;

    public PlatformRoleService(AppDbContext db, IAuditTrail audit, ILogger<PlatformRoleService> logger)
    {
        _db = db;
        _audit = audit;
        _logger = logger;
    }

    public async Task<RoleChange?> SetRoleAsync(string email, string role, CancellationToken cancellationToken)
    {
        EnsureKnown(role);
        var userId = await FindAsync(email, cancellationToken);
        return await SetRoleAsync(userId, role, "Set by an operator command.", cancellationToken);
    }

    /// <summary>Only ever raises: granting Admin to a super administrator leaves them as they are (use set-role to lower).</summary>
    public async Task<bool> GrantAsync(string email, string role, CancellationToken cancellationToken)
    {
        EnsureKnown(role);
        var userId = await FindAsync(email, cancellationToken);
        var current = await AccountRoles.PrimaryAsync(_db, userId, cancellationToken);
        if (Rank(current) < Rank(role))
        {
            return false;
        }
        return await SetRoleAsync(userId, role, "Granted by an operator command.", cancellationToken) is not null;
    }

    public async Task<bool> RevokeAsync(string email, string role, CancellationToken cancellationToken)
    {
        EnsureKnown(role);
        var userId = await FindAsync(email, cancellationToken);
        if (await AccountRoles.PrimaryAsync(_db, userId, cancellationToken) != role || role == PlatformRoles.User)
        {
            return false;
        }
        return await SetRoleAsync(userId, PlatformRoles.User, "Removed by an operator command.", cancellationToken) is not null;
    }

    /// <summary>Gives an account exactly one role, audited with <paramref name="reason"/>; null when unchanged.</summary>
    internal async Task<RoleChange?> SetRoleAsync(Guid userId, string role, string reason, CancellationToken cancellationToken)
    {
        var from = await AccountRoles.PrimaryAsync(_db, userId, cancellationToken);
        var held = await _db.UserRoles.CountAsync(ur => ur.UserId == userId, cancellationToken);
        if (from == role && held == 1)
        {
            return null;
        }
        await AccountRoles.ReplaceAsync(_db, userId, role, cancellationToken);
        _audit.Record(AuditActions.UserRoleChanged, "User", userId, before: new { role = from }, after: new { role, reason });
        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogWarning("User {UserId} now has role {Role} (was {Previous})", userId, role, from);
        return new RoleChange(userId, from, role);
    }

    /// <summary>0 is the highest (SuperAdmin).</summary>
    private static int Rank(string role) => PlatformRoles.All.ToList().IndexOf(role);

    private async Task<Guid> FindAsync(string email, CancellationToken cancellationToken)
    {
        var normalized = (email ?? string.Empty).Trim().ToUpperInvariant();
        return await _db.Users.Where(u => u.NormalizedEmail == normalized).Select(u => (Guid?)u.Id).SingleOrDefaultAsync(cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "No account uses that email address.", ErrorType.NotFound);
    }

    private static void EnsureKnown(string role)
    {
        if (!PlatformRoles.IsKnown(role))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"Unknown role '{role}'. Known roles: {string.Join(", ", PlatformRoles.All)}.",
                ErrorType.Validation);
        }
    }
}
