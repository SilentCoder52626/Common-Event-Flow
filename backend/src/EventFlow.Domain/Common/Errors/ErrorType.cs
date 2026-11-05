namespace EventFlow.Domain.Common.Errors;

/// <summary>
/// Category of an application error. The API layer maps each category to an HTTP status,
/// so domain code never needs to know about HTTP.
/// </summary>
public enum ErrorType
{
    /// <summary>The request is well-formed but violates a business rule (HTTP 422).</summary>
    BusinessRule,

    /// <summary>The request input is invalid (HTTP 400).</summary>
    Validation,

    /// <summary>The target resource does not exist or is not visible to the caller (HTTP 404).</summary>
    NotFound,

    /// <summary>The operation conflicts with current state, e.g. concurrency or duplicates (HTTP 409).</summary>
    Conflict,

    /// <summary>The caller is authenticated but not allowed to perform the operation (HTTP 403).</summary>
    Forbidden,

    /// <summary>The caller is not authenticated (HTTP 401).</summary>
    Unauthorized,
}
