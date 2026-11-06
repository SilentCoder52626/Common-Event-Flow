using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Identity;

// Separate providers give each token kind its own lifetime and its own data-protection purpose,
// so a password-reset token can never be used to confirm an email, or the other way round.

public sealed class EmailConfirmationTokenProviderOptions : DataProtectionTokenProviderOptions
{
    public const string ProviderName = "EmailConfirmation";

    public EmailConfirmationTokenProviderOptions()
    {
        Name = ProviderName;
        TokenLifespan = IdentityPolicy.EmailConfirmationTokenLifetime;
    }
}

public sealed class EmailConfirmationTokenProvider : DataProtectorTokenProvider<ApplicationUser>
{
    public EmailConfirmationTokenProvider(
        IDataProtectionProvider dataProtectionProvider,
        IOptions<EmailConfirmationTokenProviderOptions> options,
        ILogger<DataProtectorTokenProvider<ApplicationUser>> logger)
        : base(dataProtectionProvider, options, logger)
    {
    }
}

/// <summary>
/// Reset tokens embed the user's security stamp. Resetting the password changes the stamp, so
/// each reset token works only once, and any older reset tokens stop working too.
/// </summary>
public sealed class PasswordResetTokenProviderOptions : DataProtectionTokenProviderOptions
{
    public const string ProviderName = "PasswordReset";

    public PasswordResetTokenProviderOptions()
    {
        Name = ProviderName;
        TokenLifespan = IdentityPolicy.PasswordResetTokenLifetime;
    }
}

public sealed class PasswordResetTokenProvider : DataProtectorTokenProvider<ApplicationUser>
{
    public PasswordResetTokenProvider(
        IDataProtectionProvider dataProtectionProvider,
        IOptions<PasswordResetTokenProviderOptions> options,
        ILogger<DataProtectorTokenProvider<ApplicationUser>> logger)
        : base(dataProtectionProvider, options, logger)
    {
    }
}
