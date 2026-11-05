using EventFlow.Application.Common;

namespace EventFlow.Api.Infrastructure.Correlation;

public sealed class HttpCorrelationIdAccessor : ICorrelationIdAccessor
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public HttpCorrelationIdAccessor(IHttpContextAccessor httpContextAccessor)
        => _httpContextAccessor = httpContextAccessor;

    public string? CorrelationId => _httpContextAccessor.HttpContext?.TraceIdentifier;
}
