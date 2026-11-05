using Serilog.Context;

namespace EventFlow.Api.Infrastructure.Correlation;

/// <summary>
/// Resolves the correlation ID for each request and makes it the request's
/// <see cref="HttpContext.TraceIdentifier"/>. The same value is then returned in the response
/// header, attached to every log event and written as <c>traceId</c> in error responses.
/// </summary>
public sealed class CorrelationIdMiddleware
{
    public const string LogPropertyName = "CorrelationId";

    private readonly RequestDelegate _next;

    public CorrelationIdMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = CorrelationId.Resolve(context.Request.Headers[CorrelationId.HeaderName]);

        context.TraceIdentifier = correlationId;
        context.Response.Headers[CorrelationId.HeaderName] = correlationId;

        using (LogContext.PushProperty(LogPropertyName, correlationId))
        {
            await _next(context);
        }
    }
}
