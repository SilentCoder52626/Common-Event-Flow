namespace EventFlow.Application.Common;

/// <summary>
/// Gives application services the correlation ID of the current operation, for example to
/// stamp audit records. Returns null outside a request (background jobs supply their own).
/// </summary>
public interface ICorrelationIdAccessor
{
    string? CorrelationId { get; }
}
