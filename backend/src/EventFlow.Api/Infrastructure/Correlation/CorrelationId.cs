namespace EventFlow.Api.Infrastructure.Correlation;

/// <summary>Rules for accepting or generating a request correlation ID.</summary>
public static class CorrelationId
{
    public const string HeaderName = "X-Correlation-ID";
    public const int MaxLength = 64;

    /// <summary>
    /// Returns the incoming ID if it is safe to reuse, otherwise a new one. Untrusted values are
    /// restricted to a short, safe character set so they cannot inject content into logs or headers.
    /// </summary>
    public static string Resolve(string? incoming) => IsValid(incoming) ? incoming! : NewId();

    public static bool IsValid(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > MaxLength)
        {
            return false;
        }

        foreach (var c in value)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or ':'))
            {
                return false;
            }
        }

        return true;
    }

    public static string NewId() => Guid.NewGuid().ToString("N");
}
