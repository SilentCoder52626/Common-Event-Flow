using EventFlow.Domain.Common.Errors;
using Microsoft.AspNetCore.Diagnostics;

namespace EventFlow.Api.Infrastructure.Errors;

/// <summary>
/// Converts exceptions into Problem Details responses. A <see cref="DomainException"/> returns its
/// code and message. Anything else returns a generic 500 whose body never includes exception
/// details; those go only to the log, linked by the trace ID.
/// </summary>
public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private const int ClientClosedRequest = 499;

    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) => _logger = logger;

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            _logger.LogInformation("Request aborted by the client");
            httpContext.Response.StatusCode = ClientClosedRequest;
            return true;
        }

        var problem = exception switch
        {
            DomainException domain => HandleDomain(httpContext, domain),
            _ => HandleUnexpected(httpContext, exception),
        };

        httpContext.Response.StatusCode = problem.Status!.Value;
        await httpContext.Response.WriteAsJsonAsync(
            problem, problem.GetType(), options: null, ApiProblems.ContentType, cancellationToken);
        return true;
    }

    private Microsoft.AspNetCore.Mvc.ProblemDetails HandleDomain(HttpContext context, DomainException exception)
    {
        var status = ErrorTypeStatusMapper.ToStatusCode(exception.Type);
        _logger.LogWarning("Request failed with {ErrorCode} ({StatusCode})", exception.Code, status);
        return ApiProblems.Create(context, status, exception.Code, exception.Message);
    }

    private Microsoft.AspNetCore.Mvc.ProblemDetails HandleUnexpected(HttpContext context, Exception exception)
    {
        _logger.LogError(exception, "Unhandled exception");
        return ApiProblems.Create(
            context,
            StatusCodes.Status500InternalServerError,
            ErrorCodes.InternalError,
            "An unexpected error occurred. Quote the traceId when contacting support.");
    }
}
