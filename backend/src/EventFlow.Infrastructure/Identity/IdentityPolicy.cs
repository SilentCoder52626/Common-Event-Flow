using Microsoft.AspNetCore.Identity;

namespace EventFlow.Infrastructure.Identity;

/// <summary>
/// Account security rules (FR-ACC-02, PRD §10.3). Length matters most for password strength,
/// so the minimum is long and the character rules are moderate.
/// </summary>
public static class IdentityPolicy
{
    public const int PasswordMinLength = 10;
    public const int PasswordMaxLength = 128; // bounds hashing cost per request
    public const int PasswordMinUniqueChars = 4;
    public const int MaxFailedSignInAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan EmailConfirmationTokenLifetime = TimeSpan.FromHours(24);
    public static readonly TimeSpan PasswordResetTokenLifetime = TimeSpan.FromHours(1);

    public static void Apply(IdentityOptions options)
    {
        options.User.RequireUniqueEmail = true;
        // The user name is the email address, so allow every character an email may contain.
        options.User.AllowedUserNameCharacters = string.Empty;

        options.Password.RequiredLength = PasswordMinLength;
        options.Password.RequiredUniqueChars = PasswordMinUniqueChars;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = false;

        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = MaxFailedSignInAttempts;
        options.Lockout.DefaultLockoutTimeSpan = LockoutDuration;

        // Accounts must prove they own their email address before signing in (FR-ACC-04).
        options.SignIn.RequireConfirmedEmail = true;
        options.Tokens.EmailConfirmationTokenProvider = EmailConfirmationTokenProviderOptions.ProviderName;
        options.Tokens.PasswordResetTokenProvider = PasswordResetTokenProviderOptions.ProviderName;
    }
}
