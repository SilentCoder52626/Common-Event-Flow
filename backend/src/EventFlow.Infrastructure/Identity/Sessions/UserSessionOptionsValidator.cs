using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Identity.Sessions;

public sealed class UserSessionOptionsValidator : IValidateOptions<UserSessionOptions>
{
    public ValidateOptionsResult Validate(string? name, UserSessionOptions options)
    {
        var failures = new List<string>();

        if (options.RefreshTokenLifetimeDays is < 1 or > 90)
        {
            failures.Add("Sessions:RefreshTokenLifetimeDays must be between 1 and 90.");
        }

        if (options.SessionMaxLifetimeDays < options.RefreshTokenLifetimeDays || options.SessionMaxLifetimeDays > 365)
        {
            failures.Add("Sessions:SessionMaxLifetimeDays must be at least RefreshTokenLifetimeDays and at most 365.");
        }

        if (options.ReuseGraceSeconds is < 0 or > 120)
        {
            failures.Add("Sessions:ReuseGraceSeconds must be between 0 and 120.");
        }

        if (options.MaxActiveSessionsPerUser is < 1 or > 100)
        {
            failures.Add("Sessions:MaxActiveSessionsPerUser must be between 1 and 100.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
