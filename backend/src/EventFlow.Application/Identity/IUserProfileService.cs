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

/// <summary>Grants or removes platform roles. Used by the operator CLI; admin screens come in Phase 9.4.</summary>
public interface IRoleAdministration
{
    /// <returns>True if the role was added, false if the user already had it.</returns>
    Task<bool> GrantAsync(string email, string role, CancellationToken cancellationToken);

    /// <returns>True if the role was removed, false if the user did not have it.</returns>
    Task<bool> RevokeAsync(string email, string role, CancellationToken cancellationToken);
}
