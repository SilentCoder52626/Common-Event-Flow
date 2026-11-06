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

        // Email verification arrives in Phase 1.3; sign-in will then require a confirmed email.
        options.SignIn.RequireConfirmedEmail = false;
    }
}
