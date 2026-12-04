using EventFlow.Application.Common;
using EventFlow.Domain.Identity;

namespace EventFlow.Application.Admin;

/// <summary>Administrators' view of accounts (FR-ADM-01). Failures throw DomainException.</summary>
public interface IAdminUserService
{
    /// <summary>Accounts matching the query, newest first.</summary>
    Task<PagedResult<AdminUserRow>> SearchAsync(AdminUserQuery query, PageRequest page, CancellationToken cancellationToken);

    Task<AdminUserDetail> GetAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Suspends or reinstates an account, with a reason (audited). Suspending signs the person out
    /// everywhere. Nobody changes their own account or a super administrator's; only a super
    /// administrator changes an administrator's; deactivated accounts stay as their owners left them.
    /// </summary>
    Task<AdminUserDetail> SetStatusAsync(Guid adminUserId, Guid userId, UserStatus status, string? reason, CancellationToken cancellationToken);

    /// <summary>
    /// A super administrator makes an account a regular user or an administrator, with a reason
    /// (audited). Not their own account, not another super administrator, not a closed account, and
    /// a suspended account is reinstated before it can become an administrator. Takes effect on the
    /// account's next request: admin access is checked against the database.
    /// </summary>
    Task<AdminUserDetail> SetRoleAsync(Guid superAdminUserId, Guid userId, string role, string? reason, CancellationToken cancellationToken);
}

/// <summary>Which accounts to list: Search is part of a name or email address; Role one of <see cref="PlatformRoles"/>.</summary>
public sealed record AdminUserQuery(string? Search = null, UserStatus? Status = null, string? Role = null);

public sealed record AdminUserRow(
    Guid Id,
    string Name,
    string Email,
    bool EmailConfirmed,
    UserStatus Status,
    string Role,
    DateTimeOffset CreatedAtUtc);

public sealed record AdminUserDetail(
    AdminUserRow User,
    int EventsOrganized,
    int Bookings,
    int ActiveSessions,
    DateTimeOffset? LastActiveAtUtc,
    IReadOnlyList<AdminActionRecord> StatusHistory);

/// <summary>An administrator action on record, from the audit log; newest first. Role: the role it gave, for role changes.</summary>
public sealed record AdminActionRecord(string Action, string? Reason, DateTimeOffset AtUtc, Guid? ByUserId, string? ByName, string? Role = null);
