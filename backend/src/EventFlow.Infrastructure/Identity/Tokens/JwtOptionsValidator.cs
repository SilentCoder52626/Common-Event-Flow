using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Identity.Tokens;

/// <summary>Stops the API at startup if the JWT settings are missing, placeholder or weak.</summary>
public sealed class JwtOptionsValidator : IValidateOptions<JwtOptions>
{
    public ValidateOptionsResult Validate(string? name, JwtOptions options)
    {
        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.Issuer))
        {
            failures.Add("Jwt:Issuer is required.");
        }

        if (string.IsNullOrWhiteSpace(options.Audience))
        {
            failures.Add("Jwt:Audience is required.");
        }

        if (string.IsNullOrWhiteSpace(options.SigningKey) || options.SigningKey.Contains("CHANGE_ME", StringComparison.Ordinal))
        {
            failures.Add("Jwt:SigningKey is not set. Run scripts/dev-setup.sh locally, or supply it from a secret store.");
        }
        else if (!JwtOptions.TryDecodeKey(options.SigningKey, out var bytes))
        {
            failures.Add("Jwt:SigningKey must be base64-encoded.");
        }
        else if (bytes < JwtOptions.MinSigningKeyBytes)
        {
            failures.Add($"Jwt:SigningKey must decode to at least {JwtOptions.MinSigningKeyBytes} bytes (got {bytes}).");
        }

        if (options.AccessTokenLifetimeMinutes is < 1 or > JwtOptions.MaxAccessTokenLifetimeMinutes)
        {
            failures.Add($"Jwt:AccessTokenLifetimeMinutes must be between 1 and {JwtOptions.MaxAccessTokenLifetimeMinutes}.");
        }

        if (options.ClockSkewSeconds is < 0 or > 300)
        {
            failures.Add("Jwt:ClockSkewSeconds must be between 0 and 300.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
