using EventFlow.Application.Identity;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Identity;
using EventFlow.Infrastructure.Identity.Sessions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Identity;

public sealed class IdentityService : IIdentityService
{
    // Same message for unknown email and wrong password, so sign-in does not reveal which
    // emails have accounts.
    private const string InvalidCredentialsMessage = "Email or password is incorrect.";

    private static readonly ApplicationUser TimingDummyUser = new();

    private readonly UserManager<ApplicationUser> _users;
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly IPasswordHasher<ApplicationUser> _passwordHasher;
    private readonly SessionService _sessions;
    private readonly ILogger<IdentityService> _logger;

    public IdentityService(
        UserManager<ApplicationUser> users,
        SignInManager<ApplicationUser> signIn,
        IPasswordHasher<ApplicationUser> passwordHasher,
        SessionService sessions,
        ILogger<IdentityService> logger)
    {
        _users = users;
        _signIn = signIn;
        _passwordHasher = passwordHasher;
        _sessions = sessions;
        _logger = logger;
    }

    public async Task<UserSummary> RegisterAsync(RegisterUserCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        var email = command.Email.Trim();
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            Name = command.Name.Trim(),
            Status = UserStatus.Active,
        };

        var result = await _users.CreateAsync(user, command.Password);
        if (!result.Succeeded)
        {
            if (IdentityErrorMapper.IsDuplicateAccount(result.Errors))
            {
                throw new DomainException(
                    ErrorCodes.EmailAlreadyRegistered,
                    "An account with this email already exists. Sign in or reset your password.",
                    ErrorType.Conflict);
            }

            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The account could not be created.",
                ErrorType.Validation,
                IdentityErrorMapper.ToFieldErrors(result.Errors));
        }

        _logger.LogInformation("User {UserId} registered", user.Id);
        return UserSummaries.From(user, []);
    }

    public async Task<LoginResult> LoginAsync(LoginCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        var user = await _users.FindByEmailAsync(command.Email.Trim());
        if (user is null)
        {
            // Spend the same hashing time as a real check, so response timing does not reveal
            // whether the email is registered.
            _passwordHasher.HashPassword(TimingDummyUser, command.Password);
            throw InvalidCredentials();
        }

        var check = await _signIn.CheckPasswordSignInAsync(user, command.Password, lockoutOnFailure: true);

        if (check.IsLockedOut)
        {
            _logger.LogWarning("Sign-in blocked for locked-out user {UserId}", user.Id);
            throw new DomainException(
                ErrorCodes.AccountLocked,
                "Too many failed sign-in attempts. Try again later or reset your password.",
                ErrorType.Forbidden);
        }

        if (check.IsNotAllowed)
        {
            throw new DomainException(
                ErrorCodes.EmailNotConfirmed,
                "Confirm your email address before signing in.",
                ErrorType.Forbidden);
        }

        if (!check.Succeeded)
        {
            throw InvalidCredentials();
        }

        // Account status is checked only after the password is proven, so it is never revealed
        // to someone who does not know the password.
        switch (user.Status)
        {
            case UserStatus.Suspended:
                _logger.LogWarning("Sign-in refused for suspended user {UserId}", user.Id);
                throw new DomainException(
                    ErrorCodes.AccountSuspended,
                    "This account has been suspended. Contact support for help.",
                    ErrorType.Forbidden);
            case UserStatus.Deactivated:
                throw new DomainException(
                    ErrorCodes.AccountDeactivated,
                    "This account has been deactivated.",
                    ErrorType.Forbidden);
        }

        var roles = await _users.GetRolesAsync(user);
        var result = await _sessions.StartAsync(user, roles, command.Client, cancellationToken);
        _logger.LogInformation("User {UserId} signed in", user.Id);
        return result;
    }

    private static DomainException InvalidCredentials() =>
        new(ErrorCodes.InvalidCredentials, InvalidCredentialsMessage, ErrorType.Unauthorized);
}
