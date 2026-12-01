using EventFlow.Application.Common;
using EventFlow.Application.Notifications;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Notifications;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.Infrastructure.Notifications;

public sealed class InboxService : IInboxService
{
    /// <summary>"Mark all read" works through at most this many at a time (an inbox is never this far behind in practice).</summary>
    public const int MarkAllBatch = 500;

    private readonly AppDbContext _db;
    private readonly TimeProvider _clock;

    public InboxService(AppDbContext db, TimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    private IQueryable<Notification> Mine(Guid userId) =>
        _db.Notifications.Where(n => n.UserId == userId && n.Channel == NotificationChannel.InApp);

    public async Task<InboxPage> ListAsync(Guid userId, PageRequest page, bool unreadOnly, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        var query = Mine(userId).AsNoTracking();
        if (unreadOnly)
        {
            query = query.Where(n => n.ReadAtUtc == null);
        }
        var total = await query.CountAsync(cancellationToken);
        var rows = await query.OrderByDescending(n => n.CreatedAtUtc).ThenBy(n => n.Id)
            .Skip(page.Skip).Take(page.PageSize).ToListAsync(cancellationToken);
        var unread = unreadOnly ? total : await UnreadCountAsync(userId, cancellationToken);
        return new InboxPage(new PagedResult<InboxItemView>(rows.Select(View).ToList(), page.Page, page.PageSize, total), unread);
    }

    public Task<int> UnreadCountAsync(Guid userId, CancellationToken cancellationToken) =>
        Mine(userId).CountAsync(n => n.ReadAtUtc == null, cancellationToken);

    public async Task<InboxItemView> MarkReadAsync(Guid userId, Guid notificationId, CancellationToken cancellationToken)
    {
        var notification = await Mine(userId).SingleOrDefaultAsync(n => n.Id == notificationId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "Notification not found.", ErrorType.NotFound);
        if (notification.MarkRead(_clock.GetUtcNow()))
        {
            await SaveIgnoringRacesAsync(cancellationToken);
        }
        return View(notification);
    }

    public async Task<int> MarkAllReadAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var unread = await Mine(userId).Where(n => n.ReadAtUtc == null).OrderBy(n => n.CreatedAtUtc).Take(MarkAllBatch)
            .ToListAsync(cancellationToken);
        var changed = unread.Count(n => n.MarkRead(now));
        if (changed > 0)
        {
            await SaveIgnoringRacesAsync(cancellationToken);
        }
        return changed;
    }

    /// <summary>Marking read twice at once (two tabs) is harmless: whichever lands first wins.</summary>
    private async Task SaveIgnoringRacesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
        }
    }

    private static InboxItemView View(Notification n) =>
        new(n.Id, n.Type, n.Subject, n.Body ?? n.Subject, n.Link, n.CreatedAtUtc, n.ReadAtUtc);
}
