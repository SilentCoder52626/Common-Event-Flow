using EventFlow.Application.Common;
using EventFlow.Infrastructure.Persistence;

namespace EventFlow.Infrastructure.Audit;

public sealed class AuditTrail : IAuditTrail
{
    private readonly AppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly ICorrelationIdAccessor _correlation;
    private readonly TimeProvider _clock;

    public AuditTrail(AppDbContext db, ICurrentUser currentUser, ICorrelationIdAccessor correlation, TimeProvider clock)
    {
        _db = db;
        _currentUser = currentUser;
        _correlation = correlation;
        _clock = clock;
    }

    public void Record(string action, string entityType, Guid entityId, object? before = null, object? after = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        ArgumentException.ThrowIfNullOrWhiteSpace(entityType);

        // Added to the same DbContext as the change: both are saved by the caller's SaveChanges.
        _db.AuditLog.Add(new AuditEntry
        {
            ActorUserId = _currentUser.UserId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            CorrelationId = _correlation.CorrelationId,
            BeforeJson = AuditJson.Serialize(before),
            AfterJson = AuditJson.Serialize(after),
            CreatedAtUtc = _clock.GetUtcNow(),
        });
    }
}
