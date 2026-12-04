using EventFlow.Application.Common.Email;
using EventFlow.Application.Identity;
using EventFlow.Application.Notifications;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Identity;
using EventFlow.Infrastructure.Email;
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
    private readonly INotificationOutbox _outbox;
    private readonly AccountLinks _links;
    private readonly AccountEmailCooldown _cooldown;
    private readonly ILogger<IdentityService> _logger;

    public IdentityService(
        UserManager<ApplicationUser> users,
        SignInManager<ApplicationUser> signIn,
        IPasswordHasher<ApplicationUser> passwordHasher,
        SessionService sessions,
        INotificationOutbox outbox,
        AccountLinks links,
        AccountEmailCooldown cooldown,
        ILogger<IdentityService> logger)
    {
        _users = users;
        _signIn = signIn;
        _passwordHasher = passwordHasher;
        _sessions = sessions;
        _outbox = outbox;
        _links = links;
        _cooldown = cooldown;
        _logger = logger;
    }

    // ---- Registration ------------------------------------------------------------------------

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
                    "An account with this email already exists. Please log in instead.",
                    ErrorType.Conflict);
            }

            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The account could not be created.",
                ErrorType.Validation,
                IdentityErrorMapper.ToFieldErrors(result.Errors));
        }

        // Everyone who signs up is a regular user. Should this fail, the account still works as one
        // (no role means User), and the startup seeder gives it the role.
        try
        {
            var role = await _users.AddToRoleAsync(user, PlatformRoles.User);
            if (!role.Succeeded)
            {
                _logger.LogError("Could not give new user {UserId} the {Role} role: {Errors}", user.Id, PlatformRoles.User,
                    string.Join("; ", role.Errors.Select(e => e.Code)));
            }
        }
        catch (InvalidOperationException ex)
        {
            // The role row is missing: the database is not fully migrated.
            _logger.LogError(ex, "Could not give new user {UserId} the {Role} role", user.Id, PlatformRoles.User);
        }
        _logger.LogInformation("User {UserId} registered", user.Id);

        // The account exists even if the email fails; the user can ask for a new one.
        await SendVerificationAsync(user, cancellationToken);
        return UserSummaries.From(user, [PlatformRoles.User]);
    }

    // ---- Sign-in -----------------------------------------------------------------------------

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

        if (check.IsNotAllowed)
        {
            // Identity reports "email not confirmed" before checking the password or lockout.
            // Check both first, so the confirmation state is only revealed to the owner and
            // password guesses still count towards lockout.
            await EnsurePasswordAndLockoutAsync(user, command.Password);
            throw new DomainException(
                ErrorCodes.EmailNotConfirmed,
                "Confirm your email address before signing in. We can send you a new confirmation link.",
                ErrorType.Forbidden);
        }

        if (check.IsLockedOut)
        {
            _logger.LogWarning("Sign-in blocked for locked-out user {UserId}", user.Id);
            throw AccountLocked();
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

    // ---- Email confirmation ------------------------------------------------------------------

    public async Task ConfirmEmailAsync(Guid userId, string token, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await _users.FindByIdAsync(userId.ToString()) ?? throw InvalidToken();
        if (user.EmailConfirmed)
        {
            return; // clicking the link twice is fine
        }

        var decoded = AccountLinks.DecodeToken(token) ?? throw InvalidToken();
        var result = await _users.ConfirmEmailAsync(user, decoded);
        if (!result.Succeeded)
        {
            throw InvalidToken();
        }

        _logger.LogInformation("User {UserId} confirmed their email", user.Id);
    }

    public async Task ResendEmailConfirmationAsync(string email, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await _users.FindByEmailAsync(email.Trim());
        if (user is null || user.EmailConfirmed || user.Status != UserStatus.Active)
        {
            return;
        }

        await SendVerificationAsync(user, cancellationToken);
    }

    // ---- Password reset ----------------------------------------------------------------------

    public async Task RequestPasswordResetAsync(string email, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await _users.FindByEmailAsync(email.Trim());
        if (user is null || user.Status != UserStatus.Active)
        {
            return;
        }

        if (!await _cooldown.TryStartAsync(AccountEmailPurposes.PasswordReset, user.Id, cancellationToken))
        {
            return; // a link was sent moments ago; the response stays the same either way
        }

        var token = await _users.GeneratePasswordResetTokenAsync(user);
        var message = AccountEmails.ResetPassword(
            user.Email!, user.Name, _links.ResetPassword(user.Id, token), IdentityPolicy.PasswordResetTokenLifetime);
        if (!await TrySendAsync(message, user.Id, NotificationTypes.ResetPassword, cancellationToken))
        {
            await _cooldown.ReleaseAsync(AccountEmailPurposes.PasswordReset, user.Id, cancellationToken);
        }
        _logger.LogInformation("Password reset requested for user {UserId}", user.Id);
    }

    public async Task ResetPasswordAsync(Guid userId, string token, string newPassword, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await _users.FindByIdAsync(userId.ToString()) ?? throw InvalidToken();
        if (user.Status != UserStatus.Active)
        {
            throw InvalidToken();
        }

        var decoded = AccountLinks.DecodeToken(token) ?? throw InvalidToken();
        var result = await _users.ResetPasswordAsync(user, decoded, newPassword);
        if (!result.Succeeded)
        {
            if (IdentityErrorMapper.IsInvalidToken(result.Errors))
            {
                throw InvalidToken();
            }

            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "The new password does not meet the requirements.",
                ErrorType.Validation,
                IdentityErrorMapper.ToFieldErrors(result.Errors, passwordField: "newPassword"));
        }

        // The reset link proved control of the mailbox, so the address counts as confirmed.
        if (!user.EmailConfirmed)
        {
            user.EmailConfirmed = true;
            await _users.UpdateAsync(user);
        }

        // A reset often follows a suspected compromise: clear any lockout and sign out everywhere.
        await _users.ResetAccessFailedCountAsync(user);
        await _users.SetLockoutEndDateAsync(user, null);
        var revoked = await _sessions.RevokeAllAsync(user.Id, null, SessionRevocationReason.PasswordChanged, cancellationToken);
        _logger.LogInformation("User {UserId} reset their password; {SessionCount} sessions ended", user.Id, revoked);

        await TrySendAsync(
            AccountEmails.PasswordChanged(user.Email!, user.Name, _links.ForgotPassword()), user.Id, NotificationTypes.PasswordChanged, cancellationToken);
    }

    // ---- Helpers -----------------------------------------------------------------------------

    private async Task EnsurePasswordAndLockoutAsync(ApplicationUser user, string password)
    {
        if (await _users.IsLockedOutAsync(user))
        {
            throw AccountLocked();
        }

        if (!await _users.CheckPasswordAsync(user, password))
        {
            await _users.AccessFailedAsync(user);
            throw await _users.IsLockedOutAsync(user) ? AccountLocked() : InvalidCredentials();
        }

        await _users.ResetAccessFailedCountAsync(user);
    }

    private async Task SendVerificationAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        if (!await _cooldown.TryStartAsync(AccountEmailPurposes.Verification, user.Id, cancellationToken))
        {
            return;
        }

        var token = await _users.GenerateEmailConfirmationTokenAsync(user);
        var message = AccountEmails.VerifyEmail(
            user.Email!, user.Name, _links.VerifyEmail(user.Id, token), IdentityPolicy.EmailConfirmationTokenLifetime);
        if (!await TrySendAsync(message, user.Id, NotificationTypes.VerifyEmail, cancellationToken))
        {
            await _cooldown.ReleaseAsync(AccountEmailPurposes.Verification, user.Id, cancellationToken);
        }
    }

    /// <summary>
    /// Queues an account email for background delivery with retries (FR-NTF-06/07). Only a failure to
    /// queue it (the database) is reported here; the mail server's answer comes later, to the sender.
    /// </summary>
    /// <returns>True if the email was queued.</returns>
    private async Task<bool> TrySendAsync(EmailMessage message, Guid userId, string type, CancellationToken cancellationToken)
    {
        try
        {
            await _outbox.SendAsync(new NotificationRequest(userId, type, message), cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Could not queue the \"{Subject}\" email to user {UserId}", message.Subject, userId);
            return false;
        }
    }

    private static DomainException InvalidCredentials() =>
        new(ErrorCodes.InvalidCredentials, InvalidCredentialsMessage, ErrorType.Unauthorized);

    private static DomainException AccountLocked() => new(
        ErrorCodes.AccountLocked,
        "Too many failed sign-in attempts. Try again later or reset your password.",
        ErrorType.Forbidden);

    private static DomainException InvalidToken() => new(
        ErrorCodes.InvalidOrExpiredToken,
        "This link is invalid or has expired. Request a new one.",
        ErrorType.Validation);
}
