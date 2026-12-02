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
        if (query.Search?.Trim() is { Length: > 0 } text)
        {
            var pattern = $"%{EventSearchQuery.EscapeLike(text[..Math.Min(text.Length, 100)])}%";
            users = users.Where(u => EF.Functions.Like(u.Name, pattern, "\\") || EF.Functions.Like(u.Email!, pattern, "\\"));
        }

        var total = await users.CountAsync(cancellationToken);
        var found = await users.OrderByDescending(u => u.CreatedAtUtc).ThenBy(u => u.Id).Skip(page.Skip).Take(page.PageSize)
            .ToListAsync(cancellationToken);
        var roles = await RolesAsync(found.Select(u => u.Id).ToList(), cancellationToken);
        return new PagedResult<AdminUserRow>(
            found.Select(u => ToRow(u, roles.GetValueOrDefault(u.Id) ?? [])).ToList(), page.Page, page.PageSize, total);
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
        if ((await RolesAsync([user.Id], cancellationToken)).GetValueOrDefault(user.Id)?.Contains(PlatformRoles.Admin) == true)
        {
            throw Conflict("Administrators cannot be suspended. Remove the administrator role first.");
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

    private async Task<AdminUserDetail> DetailAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var roles = await RolesAsync([user.Id], cancellationToken);
        var events = await _db.Events.CountAsync(e => e.OrganizerUserId == user.Id, cancellationToken);
        var bookings = await _db.Bookings.CountAsync(b => b.UserId == user.Id, cancellationToken);
        var sessions = _db.UserSessions.AsNoTracking().Where(s => s.UserId == user.Id);
        var active = await sessions.CountAsync(s => s.RevokedAtUtc == null && s.ExpiresAtUtc > now, cancellationToken);
        var lastActive = await sessions.MaxAsync(s => (DateTimeOffset?)s.LastUsedAtUtc, cancellationToken);

        string[] actions = [AuditActions.UserSuspended, AuditActions.UserReinstated];
        var history = await (from a in _db.AuditLog.AsNoTracking()
                             where a.EntityId == user.Id && actions.Contains(a.Action)
                             join actor in _db.Users on a.ActorUserId equals actor.Id into actors
                             from actor in actors.DefaultIfEmpty()
                             orderby a.CreatedAtUtc descending
                             select new { a.Action, a.AfterJson, a.CreatedAtUtc, a.ActorUserId, ByName = actor.Name })
            .Take(HistoryLength)
            .ToListAsync(cancellationToken);

        return new AdminUserDetail(
            ToRow(user, roles.GetValueOrDefault(user.Id) ?? []), events, bookings, active, lastActive,
            history.Select(h => new AdminActionRecord(h.Action, ReasonFrom(h.AfterJson), h.CreatedAtUtc, h.ActorUserId, h.ByName)).ToList());
    }

    /// <summary>The "reason" recorded with an audit entry, if any.</summary>
    private static string? ReasonFrom(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("reason", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task<Dictionary<Guid, List<string>>> RolesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        (await (from ur in _db.UserRoles.AsNoTracking()
                join r in _db.Roles on ur.RoleId equals r.Id
                where userIds.Contains(ur.UserId)
                select new { ur.UserId, r.Name })
            .ToListAsync(cancellationToken))
        .GroupBy(x => x.UserId)
        .ToDictionary(g => g.Key, g => g.Select(x => x.Name!).Order(StringComparer.Ordinal).ToList());

    private static AdminUserRow ToRow(ApplicationUser u, IReadOnlyList<string> roles) =>
        new(u.Id, u.Name, u.Email ?? string.Empty, u.EmailConfirmed, u.Status, roles, u.CreatedAtUtc);

    private static DomainException NotFound() => new(ErrorCodes.NotFound, "User not found.", ErrorType.NotFound);

    private static DomainException Conflict(string message) => new(ErrorCodes.Conflict, message, ErrorType.Conflict);
}
