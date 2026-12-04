using System.Text.Json;
using EventFlow.Application.Admin;
using EventFlow.Application.Common;
using EventFlow.Domain.Common;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Identity;
using EventFlow.Infrastructure.Catalog;
using EventFlow.Infrastructure.Identity;
using EventFlow.Infrastructure.Identity.Sessions;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Admin;

public sealed class AdminUserService : IAdminUserService
{
    private const int HistoryLength = 20;

    private readonly AppDbContext _db;
    private readonly IAuditTrail _audit;
    private readonly TimeProvider _clock;
    private readonly ILogger<AdminUserService> _logger;

    public AdminUserService(AppDbContext db, IAuditTrail audit, TimeProvider clock, ILogger<AdminUserService> logger)
    {
        _db = db;
        _audit = audit;
        _clock = clock;
        _logger = logger;
    }

    public async Task<PagedResult<AdminUserRow>> SearchAsync(AdminUserQuery query, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(page);

        var users = _db.Users.AsNoTracking();
        if (query.Status is { } status)
        {
            users = users.Where(u => u.Status == status);
        }
        if (query.Role is { Length: > 0 } role)
        {
            if (!PlatformRoles.IsKnown(role))
            {
                throw new DomainException(ErrorCodes.ValidationFailed, "Unknown role.", ErrorType.Validation,
                    new Dictionary<string, string[]> { ["role"] = [$"One of {string.Join(", ", PlatformRoles.All)}."] });
            }
            // An account's role is the highest it holds, so "Admin" excludes super administrators.
            var higher = PlatformRoles.All.TakeWhile(r => r != role).ToList();
            var holders = _db.UserRoles.Join(_db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.Name });
            users = role == PlatformRoles.User
                ? users.Where(u => !holders.Any(h => h.UserId == u.Id && h.Name != PlatformRoles.User))
                : users.Where(u => holders.Any(h => h.UserId == u.Id && h.Name == role)
                    && !holders.Any(h => h.UserId == u.Id && higher.Contains(h.Name!)));
        }
        if (query.Search?.Trim() is { Length: > 0 } text)
        {
            var pattern = $"%{EventSearchQuery.EscapeLike(text[..Math.Min(text.Length, 100)])}%";
            users = users.Where(u => EF.Functions.Like(u.Name, pattern, "\\") || EF.Functions.Like(u.Email!, pattern, "\\"));
        }

        var total = await users.CountAsync(cancellationToken);
        var found = await users.OrderByDescending(u => u.CreatedAtUtc).ThenBy(u => u.Id).Skip(page.Skip).Take(page.PageSize)
            .ToListAsync(cancellationToken);
        var roles = await AccountRoles.PrimaryAsync(_db, found.Select(u => u.Id).ToList(), cancellationToken);
        return new PagedResult<AdminUserRow>(found.Select(u => ToRow(u, roles[u.Id])).ToList(), page.Page, page.PageSize, total);
    }

    public async Task<AdminUserDetail> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await _db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, cancellationToken) ?? throw NotFound();
        return await DetailAsync(user, cancellationToken);
    }

    public async Task<AdminUserDetail> SetStatusAsync(
        Guid adminUserId, Guid userId, UserStatus status, string? reason, CancellationToken cancellationToken)
    {
        if (status is not (UserStatus.Active or UserStatus.Suspended))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "An account can be suspended or made active again.", ErrorType.Validation,
                new Dictionary<string, string[]> { ["status"] = ["Active or Suspended."] });
        }
        var why = AdminReason.Require(reason);
        var user = await _db.Users.SingleOrDefaultAsync(u => u.Id == userId, cancellationToken) ?? throw NotFound();

        if (user.Id == adminUserId)
        {
            throw Conflict("You cannot change the status of your own account.");
        }
        var roles = await AccountRoles.PrimaryAsync(_db, [user.Id, adminUserId], cancellationToken);
        if (roles[user.Id] == PlatformRoles.SuperAdmin)
        {
            throw Conflict("Super administrators cannot be suspended here.");
        }
        if (roles[user.Id] == PlatformRoles.Admin && roles[adminUserId] != PlatformRoles.SuperAdmin)
        {
            throw new DomainException(ErrorCodes.Forbidden, "Only a super administrator can suspend or reinstate an administrator.",
                ErrorType.Forbidden);
        }
        if (user.Status == UserStatus.Deactivated)
        {
            throw Conflict("This account was closed by its owner, so its status cannot be changed here.");
        }
        if (user.Status == status)
        {
            throw Conflict(status == UserStatus.Suspended ? "This account is already suspended." : "This account is already active.");
        }

        var before = user.Status;
        user.Status = status;
        var signedOut = 0;
        if (status == UserStatus.Suspended)
        {
            // Sign them out everywhere: no refresh works any more, and the short-lived access token
            // they hold is refused wherever it matters (sign-in, refresh, booking) as the status is checked.
            var now = _clock.GetUtcNow();
            var sessions = await _db.UserSessions.Where(s => s.UserId == user.Id && s.RevokedAtUtc == null).ToListAsync(cancellationToken);
            sessions.ForEach(s => s.Revoke(now, SessionRevocationReason.RevokedByAdministrator));
            signedOut = sessions.Count;
        }
        _audit.Record(
            status == UserStatus.Suspended ? AuditActions.UserSuspended : AuditActions.UserReinstated,
            "User", user.Id,
            before: new { status = before },
            after: new { status, reason = why, sessionsEnded = signedOut });

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw Conflict("The account was changed at the same moment. Reload it and try again.");
        }
        _logger.LogInformation("Administrator {AdminId} set user {UserId} to {Status}", adminUserId, user.Id, status);
        return await DetailAsync(user, cancellationToken);
    }

    public async Task<AdminUserDetail> SetRoleAsync(
        Guid superAdminUserId, Guid userId, string role, string? reason, CancellationToken cancellationToken)
    {
        if (!PlatformRoles.Assignable.Contains(role, StringComparer.Ordinal))
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "Choose a role an administrator can be given.", ErrorType.Validation,
                new Dictionary<string, string[]>
                {
                    ["role"] = [$"{PlatformRoles.User} or {PlatformRoles.Admin}. Super administrators are set up by the platform's operators."],
                });
        }
        var why = AdminReason.Require(reason);
        var user = await _db.Users.SingleOrDefaultAsync(u => u.Id == userId, cancellationToken) ?? throw NotFound();
        var roles = await AccountRoles.PrimaryAsync(_db, [user.Id, superAdminUserId], cancellationToken);

        // The endpoint's policy already requires it; checked again so the rule holds wherever this is called.
        if (roles[superAdminUserId] != PlatformRoles.SuperAdmin)
        {
            throw new DomainException(ErrorCodes.Forbidden, "Only a super administrator can change roles.", ErrorType.Forbidden);
        }
        if (user.Id == superAdminUserId)
        {
            throw Conflict("You cannot change your own role.");
        }
        if (roles[user.Id] == PlatformRoles.SuperAdmin)
        {
            throw Conflict("A super administrator's role is changed by the platform's operators, not here.");
        }
        if (user.Status == UserStatus.Deactivated)
        {
            throw Conflict("This account was closed by its owner, so its role cannot be changed.");
        }
        if (user.Status == UserStatus.Suspended && role == PlatformRoles.Admin)
        {
            throw Conflict("This account is suspended. Reinstate it before making it an administrator.");
        }
        if (roles[user.Id] == role)
        {
            throw Conflict(role == PlatformRoles.Admin ? "This account is already an administrator." : "This account is already a regular user.");
        }

        await AccountRoles.ReplaceAsync(_db, user.Id, role, cancellationToken);
        _audit.Record(AuditActions.UserRoleChanged, "User", user.Id, before: new { role = roles[user.Id] }, after: new { role, reason = why });
        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogWarning("Super administrator {AdminId} changed user {UserId} from {From} to {To}", superAdminUserId, user.Id, roles[user.Id], role);
        return await DetailAsync(user, cancellationToken);
    }

    private async Task<AdminUserDetail> DetailAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var role = await AccountRoles.PrimaryAsync(_db, user.Id, cancellationToken);
        var events = await _db.Events.CountAsync(e => e.OrganizerUserId == user.Id, cancellationToken);
        var bookings = await _db.Bookings.CountAsync(b => b.UserId == user.Id, cancellationToken);
        var sessions = _db.UserSessions.AsNoTracking().Where(s => s.UserId == user.Id);
        var active = await sessions.CountAsync(s => s.RevokedAtUtc == null && s.ExpiresAtUtc > now, cancellationToken);
        var lastActive = await sessions.MaxAsync(s => (DateTimeOffset?)s.LastUsedAtUtc, cancellationToken);

        string[] actions = [AuditActions.UserSuspended, AuditActions.UserReinstated, AuditActions.UserRoleChanged, AuditActions.RoleGranted, AuditActions.RoleRevoked];
        var history = await (from a in _db.AuditLog.AsNoTracking()
                             where a.EntityId == user.Id && actions.Contains(a.Action)
                             join actor in _db.Users on a.ActorUserId equals actor.Id into actors
                             from actor in actors.DefaultIfEmpty()
                             orderby a.CreatedAtUtc descending
                             select new { a.Action, a.AfterJson, a.CreatedAtUtc, a.ActorUserId, ByName = actor.Name })
            .Take(HistoryLength)
            .ToListAsync(cancellationToken);

        return new AdminUserDetail(
            ToRow(user, role), events, bookings, active, lastActive,
            history.Select(h => new AdminActionRecord(
                h.Action, StringFrom(h.AfterJson, "reason"), h.CreatedAtUtc, h.ActorUserId, h.ByName, StringFrom(h.AfterJson, "role"))).ToList());
    }

    /// <summary>A text property recorded with an audit entry, if any.</summary>
    private static string? StringFrom(string? json, string property)
    {
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty(property, out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static AdminUserRow ToRow(ApplicationUser u, string role) =>
        new(u.Id, u.Name, u.Email ?? string.Empty, u.EmailConfirmed, u.Status, role, u.CreatedAtUtc);

    private static DomainException NotFound() => new(ErrorCodes.NotFound, "User not found.", ErrorType.NotFound);

    private static DomainException Conflict(string message) => new(ErrorCodes.Conflict, message, ErrorType.Conflict);
}
