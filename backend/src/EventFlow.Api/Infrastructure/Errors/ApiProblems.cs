using System.Text.Json;
using EventFlow.Domain.Common.Errors;
using FluentValidation.Results;
using Microsoft.AspNetCore.Mvc;

namespace EventFlow.Api.Infrastructure.Errors;

/// <summary>
/// Builds the single error shape used by every API error response (PRD §16.1):
/// RFC 9457 Problem Details plus <c>code</c> (stable app error code), <c>traceId</c>
/// (the request correlation ID) and, for validation failures, <c>errors</c> per field.
/// </summary>
public static class ApiProblems
{
    public const string ContentType = "application/problem+json";
    public const string CodeKey = "code";
    public const string TraceIdKey = "traceId";

    /// <summary>
    /// Adds the shared extensions. An existing <c>code</c> is kept; otherwise one is derived from
    /// the status. <c>traceId</c> is always set from the request's correlation ID.
    /// </summary>
    public static void Enrich(ProblemDetails problem, HttpContext context)
    {
        problem.Status ??= context.Response.StatusCode;
        problem.Instance ??= context.Request.Path;

        if (!problem.Extensions.TryGetValue(CodeKey, out var code) || code is null)
        {
            problem.Extensions[CodeKey] = DefaultCodeFor(problem.Status.Value);
        }

        problem.Extensions[TraceIdKey] = context.TraceIdentifier;
    }

    /// <summary>
    /// Builds a problem for a known error with an explicit application code. When field errors
    /// are given, the result carries them in <c>errors</c>, like request validation failures.
    /// </summary>
    public static ProblemDetails Create(
        HttpContext context,
        int status,
        string code,
        string detail,
        IReadOnlyDictionary<string, string[]>? errors = null)
    {
        var problem = errors is { Count: > 0 }
            ? new HttpValidationProblemDetails(errors.ToDictionary(e => ToFieldName(e.Key), e => e.Value))
            : new ProblemDetails();
        problem.Status = status;
        problem.Title = TitleFor(status);
        problem.Detail = detail;
        problem.Extensions[CodeKey] = code;
        Enrich(problem, context);
        return problem;
    }

    /// <summary>The problem for an expected failure: its code, message, field errors and mapped status.</summary>
    public static ProblemDetails FromDomainException(HttpContext context, DomainException exception) => Create(
        context,
        ErrorTypeStatusMapper.ToStatusCode(exception.Type),
        exception.Code,
        exception.Message,
        exception.Errors);

    /// <summary>
    /// Writes a problem response. Endpoints that must keep response headers (e.g. a cookie
    /// deletion) use this directly, because the exception handler clears headers before writing.
    /// </summary>
    public static Task WriteAsync(HttpContext context, ProblemDetails problem, CancellationToken cancellationToken)
    {
        context.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;
        return context.Response.WriteAsJsonAsync(problem, problem.GetType(), options: null, ContentType, cancellationToken);
    }

    /// <summary>Response builder for FastEndpoints request-validation failures.</summary>
    public static HttpValidationProblemDetails FromValidationFailures(
        IEnumerable<ValidationFailure> failures, HttpContext context, int status)
    {
        var errors = failures
            .GroupBy(f => string.IsNullOrEmpty(f.PropertyName) ? "general" : ToFieldName(f.PropertyName))
            .ToDictionary(g => g.Key, g => g.Select(f => f.ErrorMessage).Distinct().ToArray());

        var problem = new HttpValidationProblemDetails(errors)
        {
            Status = status,
            Title = "One or more validation errors occurred.",
        };
        problem.Extensions[CodeKey] = ErrorCodes.ValidationFailed;
        Enrich(problem, context);
        return problem;
    }

    /// <summary>Field names use the same camelCase as the JSON request bodies.</summary>
    public static string ToFieldName(string propertyName) => JsonNamingPolicy.CamelCase.ConvertName(propertyName);

    public static string DefaultCodeFor(int status) => status switch
    {
        StatusCodes.Status400BadRequest => ErrorCodes.BadRequest,
        StatusCodes.Status401Unauthorized => ErrorCodes.Unauthenticated,
        StatusCodes.Status403Forbidden => ErrorCodes.Forbidden,
        StatusCodes.Status404NotFound => ErrorCodes.NotFound,
        StatusCodes.Status405MethodNotAllowed => ErrorCodes.MethodNotAllowed,
        StatusCodes.Status409Conflict => ErrorCodes.Conflict,
        StatusCodes.Status422UnprocessableEntity => ErrorCodes.ValidationFailed,
        StatusCodes.Status413PayloadTooLarge => ErrorCodes.PayloadTooLarge,
        StatusCodes.Status429TooManyRequests => ErrorCodes.RateLimited,
        _ when status >= 500 => ErrorCodes.InternalError,
        _ => ErrorCodes.BadRequest,
    };

    private static string TitleFor(int status) => status switch
    {
        StatusCodes.Status400BadRequest => "Bad Request",
        StatusCodes.Status401Unauthorized => "Unauthorized",
        StatusCodes.Status403Forbidden => "Forbidden",
        StatusCodes.Status404NotFound => "Not Found",
        StatusCodes.Status409Conflict => "Conflict",
        StatusCodes.Status422UnprocessableEntity => "Business rule violation",
        StatusCodes.Status413PayloadTooLarge => "Payload Too Large",
        StatusCodes.Status429TooManyRequests => "Too Many Requests",
        _ => "An error occurred",
    };
}
