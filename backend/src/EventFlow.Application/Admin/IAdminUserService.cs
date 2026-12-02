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
    /// everywhere. An administrator cannot change their own account or another administrator's, and
    /// deactivated accounts stay as their owners left them.
    /// </summary>
    Task<AdminUserDetail> SetStatusAsync(Guid adminUserId, Guid userId, UserStatus status, string? reason, CancellationToken cancellationToken);
}

/// <summary>Which accounts to list: Search is part of a name or email address.</summary>
public sealed record AdminUserQuery(string? Search = null, UserStatus? Status = null);

public sealed record AdminUserRow(
    Guid Id,
    string Name,
    string Email,
    bool EmailConfirmed,
    UserStatus Status,
    IReadOnlyList<string> Roles,
    DateTimeOffset CreatedAtUtc);

public sealed record AdminUserDetail(
    AdminUserRow User,
    int EventsOrganized,
    int Bookings,
    int ActiveSessions,
    DateTimeOffset? LastActiveAtUtc,
    IReadOnlyList<AdminActionRecord> StatusHistory);

/// <summary>An administrator action on record, from the audit log; newest first.</summary>
public sealed record AdminActionRecord(string Action, string? Reason, DateTimeOffset AtUtc, Guid? ByUserId, string? ByName);
