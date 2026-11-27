using EventFlow.Application.Catalog;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Inventory;
using EventFlow.Domain.Organizers;
using EventFlow.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace EventFlow.Infrastructure.Caching;

/// <summary>
/// Invalidates the <see cref="IPublicCatalogCache"/> after any save that can change what visitors
/// see: events that are or were public, their tickets, slots, media and policies, categories,
/// organizer profiles, featured picks and account status. Doing it here, rather than in each
/// service, means a new write path cannot forget it. Booking counters change through direct SQL
/// updates, not saves; for those the cache's short entry lifetime applies.
/// </summary>
public sealed class CatalogCacheInvalidationInterceptor : SaveChangesInterceptor
{
    private readonly IPublicCatalogCache _cache;
    private bool _pending;

    public CatalogCacheInvalidationInterceptor(IPublicCatalogCache cache) => _cache = cache;

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        _pending |= AffectsPublicCatalog(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        _pending |= AffectsPublicCatalog(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        if (TakePending())
        {
            _cache.InvalidateAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
        return base.SavedChanges(eventData, result);
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (TakePending())
        {
            // Not cancellable: the data is already saved, and a skipped invalidation would leave it stale.
            await _cache.InvalidateAsync(CancellationToken.None);
        }
        return await base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        _pending = false;
        base.SaveChangesFailed(eventData);
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        _pending = false;
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    private bool TakePending()
    {
        var pending = _pending;
        _pending = false;
        return pending;
    }

    internal static bool AffectsPublicCatalog(DbContext? context)
    {
        if (context is null)
        {
            return false;
        }

        context.ChangeTracker.DetectChanges();
        return context.ChangeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Any(e => Affects(context, e));
    }

    private static bool Affects(DbContext context, EntityEntry entry) => entry.Entity switch
    {
        // A draft is never public: creating or editing one changes nothing visitors can see.
        Event => !IsDraft(entry),
        // Parts of an event matter unless that event is known to be a draft. Services load the
        // event alongside its parts, so it is usually tracked; when it is not, invalidate anyway.
        TicketType or EventSlot or EventMedia or EventPolicy => !BelongsToTrackedDraft(context, entry),
        EventCategory or OrganizerProfile or FeaturedEvent => true,
        ApplicationUser => entry.State == EntityState.Modified && entry.Property(nameof(ApplicationUser.Status)).IsModified,
        _ => false,
    };

    /// <summary>A new event (always a draft), or one that was a draft before this save and still is.</summary>
    private static bool IsDraft(EntityEntry entry)
    {
        if (entry.State == EntityState.Added)
        {
            return true;
        }
        var status = entry.Property(nameof(Event.Status));
        return status.OriginalValue is EventStatus.Draft && status.CurrentValue is EventStatus.Draft;
    }

    private static bool BelongsToTrackedDraft(DbContext context, EntityEntry part)
    {
        if (part.Property("EventId").CurrentValue is not Guid eventId)
        {
            return false;
        }
        var owner = context.ChangeTracker.Entries<Event>().FirstOrDefault(e => e.Entity.Id == eventId);
        return owner is not null && IsDraft(owner);
    }
}
