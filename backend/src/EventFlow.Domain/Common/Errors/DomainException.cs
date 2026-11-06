namespace EventFlow.Domain.Common.Errors;

/// <summary>
/// An expected, client-facing failure such as a broken business rule. The message is shown to
/// the client, so it must never contain secrets, internal identifiers or personal data.
/// Unexpected failures should be ordinary exceptions; they surface as a generic 500.
/// </summary>
public class DomainException : Exception
{
    private static readonly IReadOnlyDictionary<string, string[]> NoErrors = new Dictionary<string, string[]>();

    public DomainException(
        string code,
        string message,
        ErrorType type = ErrorType.BusinessRule,
        IReadOnlyDictionary<string, string[]>? errors = null)
        : base(message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        Code = code;
        Type = type;
        Errors = errors ?? NoErrors;
    }

    /// <summary>Stable error code, normally one of <see cref="ErrorCodes"/>.</summary>
    public string Code { get; }

    public ErrorType Type { get; }

    /// <summary>Optional per-field messages, keyed by request property name (camelCase).</summary>
    public IReadOnlyDictionary<string, string[]> Errors { get; }
}
