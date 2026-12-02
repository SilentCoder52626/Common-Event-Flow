using EventFlow.Domain.Common.Errors;

namespace EventFlow.Domain.Common;

/// <summary>
/// The reason every administrator action carries (PRD §4.4: "auditable and reason-coded"). It goes
/// into the audit log and, where the action affects someone, to them.
/// </summary>
public static class AdminReason
{
    public const int MinLength = 10;
    public const int MaxLength = 500;

    /// <summary>The trimmed reason, or a validation error on "reason".</summary>
    public static string Require(string? reason)
    {
        var clean = reason?.Trim();
        if (clean is null || clean.Length is < MinLength or > MaxLength)
        {
            throw new DomainException(
                ErrorCodes.ValidationFailed,
                "Give a reason.",
                ErrorType.Validation,
                new Dictionary<string, string[]>
                {
                    ["reason"] = [$"Give a reason of {MinLength}-{MaxLength} characters; it is kept in the audit log."],
                });
        }
        return clean;
    }
}
