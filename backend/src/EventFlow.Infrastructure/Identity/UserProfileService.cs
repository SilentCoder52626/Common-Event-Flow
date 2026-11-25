using EventFlow.Application.Common;
using EventFlow.Application.Identity;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Identity;

public sealed class UserProfileService : IUserProfileService, IRoleAdministration
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly IAuditTrail _audit;
    private readonly ILogger<UserProfileService> _logger;

    public UserProfileService(UserManager<ApplicationUser> users, IAuditTrail audit, ILogger<UserProfileService> logger)
    {
        _users = users;
        _audit = audit;
        _logger = logger;
    }

    public async Task<UserProfile> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await FindActiveAsync(userId);
        return await ToProfileAsync(user);
    }

    public async Task<UserProfile> UpdateAsync(Guid userId, UpdateProfileCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        var user = await FindActiveAsync(userId);
        var phone = string.IsNullOrWhiteSpace(command.PhoneNumber) ? null : command.PhoneNumber.Trim();

        user.Name = command.Name.Trim();
        if (!string.Equals(user.PhoneNumber, phone, StringComparison.Ordinal))
        {
            user.PhoneNumber = phone;
            user.PhoneNumberConfirmed = false; // a new number has not been verified
        }

        var result = await _users.UpdateAsync(user);
        if (!result.Succeeded)
        {
            throw result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure))
                ? new DomainException(ErrorCodes.Conflict, "Your profile was changed elsewhere. Reload and try again.", ErrorType.Conflict)
                : new DomainException(
                    ErrorCodes.ValidationFailed,
                    "The profile could not be updated.",
                    ErrorType.Validation,
                    IdentityErrorMapper.ToFieldErrors(result.Errors));
        }

        _logger.LogInformation("User {UserId} updated their profile", user.Id);
        return await ToProfileAsync(user);
    }

    public async Task<bool> GrantAsync(string email, string role, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EnsureKnownRole(role);

        var user = await FindByEmailAsync(email);
        if (await _users.IsInRoleAsync(user, role))
        {
            return false;
        }

        // Recorded first: Identity's save of the role change also saves this audit entry, atomically.
        _audit.Record(AuditActions.RoleGranted, "User", user.Id, after: new { role });
        EnsureSucceeded(await _users.AddToRoleAsync(user, role), "grant");
        _logger.LogWarning("Role {Role} granted to user {UserId}", role, user.Id);
        return true;
    }

    public async Task<bool> RevokeAsync(string email, string role, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EnsureKnownRole(role);

        var user = await FindByEmailAsync(email);
        if (!await _users.IsInRoleAsync(user, role))
        {
            return false;
        }

        _audit.Record(AuditActions.RoleRevoked, "User", user.Id, before: new { role });
        EnsureSucceeded(await _users.RemoveFromRoleAsync(user, role), "revoke");
        _logger.LogWarning("Role {Role} removed from user {UserId}", role, user.Id);
        return true;
    }

    /// <summary>
    /// A valid access token can outlive its account (deleted or suspended within the token's
    /// lifetime); such requests are treated as signed out.
    /// </summary>
    private async Task<ApplicationUser> FindActiveAsync(Guid userId)
    {
        var user = await _users.FindByIdAsync(userId.ToString());
        if (user is null || user.Status != UserStatus.Active)
        {
            throw new DomainException(ErrorCodes.Unauthenticated, "Please sign in again.", ErrorType.Unauthorized);
        }
        return user;
    }

    private async Task<ApplicationUser> FindByEmailAsync(string email) =>
        await _users.FindByEmailAsync(email.Trim())
        ?? throw new DomainException(ErrorCodes.NotFound, "No account uses that email address.", ErrorType.NotFound);

    private async Task<UserProfile> ToProfileAsync(ApplicationUser user)
    {
        var roles = await _users.GetRolesAsync(user);
        return new UserProfile(
            user.Id,
            user.Email ?? string.Empty,
            user.EmailConfirmed,
            user.Name,
            user.PhoneNumber,
            roles.Order(StringComparer.Ordinal).ToList(),
            user.CreatedAtUtc);
    }

    private static void EnsureKnownRole(string role)
    {
        if (!PlatformRoles.All.Contains(role, StringComparer.Ordinal))
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                $"Unknown role '{role}'. Known roles: {string.Join(", ", PlatformRoles.All)}.",
                ErrorType.Validation);
        }
    }

    private static void EnsureSucceeded(IdentityResult result, string action)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not {action} role: {string.Join("; ", result.Errors.Select(e => e.Description))}");
        }
    }
}
