using System.Text.Json;
using EventFlow.Application.Admin;
using EventFlow.Application.Common;
using EventFlow.Domain.Common.Errors;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.Infrastructure.Admin;

public sealed class AuditLogService : IAuditLogService
{
    private readonly AppDbContext _db;

    public AuditLogService(AppDbContext db) => _db = db;

    public async Task<PagedResult<AuditLogRecord>> SearchAsync(AuditLogQuery query, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(page);
        if (query.From is { } start && query.To is { } end && start >= end)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The start is not before the end.", ErrorType.Validation,
                new Dictionary<string, string[]> { ["from"] = ["Before the end."] });
        }

        var entries = _db.AuditLog.AsNoTracking();
        if (query.Action?.Trim() is { Length: > 0 } action)
        {
            entries = entries.Where(a => a.Action == action);
        }
        if (query.EntityType?.Trim() is { Length: > 0 } type)
        {
            entries = entries.Where(a => a.EntityType == type);
        }
        if (query.EntityId is { } entityId)
        {
            entries = entries.Where(a => a.EntityId == entityId);
        }
        if (query.ActorUserId is { } actor)
        {
            entries = entries.Where(a => a.ActorUserId == actor);
        }
        if (query.From is { } from)
        {
            entries = entries.Where(a => a.CreatedAtUtc >= from);
        }
        if (query.To is { } to)
        {
            entries = entries.Where(a => a.CreatedAtUtc < to);
        }

        var total = await entries.CountAsync(cancellationToken);
        var rows = await (
                from a in entries.OrderByDescending(a => a.CreatedAtUtc).ThenBy(a => a.Id).Skip(page.Skip).Take(page.PageSize)
                join u in _db.Users on a.ActorUserId equals u.Id into actors
                from u in actors.DefaultIfEmpty()
                select new { a, ActorName = u.Name, ActorEmail = u.Email })
            .ToListAsync(cancellationToken);
        // Joins can reorder rows; restore newest first.
        var records = rows.OrderByDescending(r => r.a.CreatedAtUtc).ThenBy(r => r.a.Id)
            .Select(r => new AuditLogRecord(
                r.a.Id, r.a.CreatedAtUtc, r.a.Action, r.a.EntityType, r.a.EntityId, r.a.ActorUserId, r.ActorName, r.ActorEmail,
                r.a.CorrelationId, Parse(r.a.BeforeJson), Parse(r.a.AfterJson)))
            .ToList();
        return new PagedResult<AuditLogRecord>(records, page.Page, page.PageSize, total);
    }

    public async Task<IReadOnlyList<string>> ActionsAsync(CancellationToken cancellationToken) =>
        await _db.AuditLog.AsNoTracking().Select(a => a.Action).Distinct().OrderBy(a => a).ToListAsync(cancellationToken);

    /// <summary>The stored snapshot as JSON; null when none, or (defensively) when it does not parse.</summary>
    private static JsonElement? Parse(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
