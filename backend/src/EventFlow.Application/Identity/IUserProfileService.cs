namespace EventFlow.Application.Identity;

/// <summary>The signed-in user's own profile (FR-ACC-06). Failures throw DomainException.</summary>
public interface IUserProfileService
{
    Task<UserProfile> GetAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Updates the fields a user may change themselves. Email changes are excluded: they need a
    /// re-verification flow of their own.
    /// </summary>
    Task<UserProfile> UpdateAsync(Guid userId, UpdateProfileCommand command, CancellationToken cancellationToken);
}

public sealed record UpdateProfileCommand(string Name, string? PhoneNumber);

public sealed record UserProfile(
    Guid Id,
    string Email,
    bool EmailConfirmed,
    string Name,
    string? PhoneNumber,
    IReadOnlyList<string> Roles,
    DateTimeOffset CreatedAtUtc);

/// <summary>
/// Sets an account's one platform role from the operator CLI (by someone with server access).
/// Administrators use <c>IAdminUserService.SetRoleAsync</c> instead, which has the admin-area rules.
/// </summary>
public interface IRoleAdministration
{
    /// <summary>Gives the account exactly <paramref name="role"/>; audited. Null when it already had it.</summary>
    Task<RoleChange?> SetRoleAsync(string email, string role, CancellationToken cancellationToken);

    /// <summary>Gives the account <paramref name="role"/>. True if it changed, false if it already had it.</summary>
    Task<bool> GrantAsync(string email, string role, CancellationToken cancellationToken);

    /// <summary>Takes <paramref name="role"/> away, back to a regular user. True if it had it.</summary>
    Task<bool> RevokeAsync(string email, string role, CancellationToken cancellationToken);
}

/// <param name="UserId">The account changed.</param>
/// <param name="From">Its role before.</param>
/// <param name="To">Its role now.</param>
public sealed record RoleChange(Guid UserId, string From, string To);
