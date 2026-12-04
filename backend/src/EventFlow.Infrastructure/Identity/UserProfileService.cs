using EventFlow.Application.Identity;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Identity;

public sealed class UserProfileService : IUserProfileService
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly ILogger<UserProfileService> _logger;

    public UserProfileService(UserManager<ApplicationUser> users, ILogger<UserProfileService> logger)
    {
        _users = users;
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
}
