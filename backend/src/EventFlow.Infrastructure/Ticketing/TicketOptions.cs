using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Ticketing;

/// <summary>"Tickets" settings.</summary>
public sealed class TicketOptions
{
    public const string SectionName = "Tickets";
    public const int MinTokenKeyBytes = 32;

    /// <summary>
    /// Base64 secret that derives each ticket's QR token. Keep it in secret configuration, like the JWT
    /// key; changing it invalidates every ticket's QR code (the public codes still work).
    /// </summary>
    public string TokenKey { get; set; } = string.Empty;

    internal byte[] KeyBytes() => Convert.FromBase64String(TokenKey);
}

public sealed class TicketOptionsValidator : IValidateOptions<TicketOptions>
{
    public ValidateOptionsResult Validate(string? name, TicketOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(options.TokenKey) || options.TokenKey.Contains("CHANGE_ME", StringComparison.Ordinal))
        {
            return ValidateOptionsResult.Fail("Tickets:TokenKey is not set. Run scripts/dev-setup.sh locally, or supply it from a secret store.");
        }
        var buffer = new byte[options.TokenKey.Length];
        if (!Convert.TryFromBase64String(options.TokenKey, buffer, out var bytes))
        {
            return ValidateOptionsResult.Fail("Tickets:TokenKey must be base64-encoded.");
        }
        return bytes >= TicketOptions.MinTokenKeyBytes
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail($"Tickets:TokenKey must decode to at least {TicketOptions.MinTokenKeyBytes} bytes (got {bytes}).");
    }
}
