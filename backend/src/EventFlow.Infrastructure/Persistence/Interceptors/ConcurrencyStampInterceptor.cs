using EventFlow.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace EventFlow.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Gives every modified <see cref="IConcurrencyStamped"/> entity a new stamp as it is saved. EF
/// still uses the stamp's original value in the UPDATE's WHERE clause, so a save based on an
/// outdated read affects no rows and fails with a concurrency error instead of overwriting.
/// </summary>
public sealed class ConcurrencyStampInterceptor : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Renew(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Renew(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private static void Renew(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        context.ChangeTracker.DetectChanges();
        foreach (var entry in context.ChangeTracker.Entries<IConcurrencyStamped>().Where(e => e.State == EntityState.Modified))
        {
            entry.Entity.RenewConcurrencyStamp();
        }
    }
}
