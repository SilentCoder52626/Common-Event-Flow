using EventFlow.Application.Notifications;
using EventFlow.Domain.Notifications;
using EventFlow.Infrastructure.Persistence;

namespace EventFlow.Infrastructure.Notifications;

public sealed class NotificationOutbox : INotificationOutbox
{
    private readonly AppDbContext _db;
    private readonly NotificationContent _content;
    private readonly TimeProvider _clock;

    public NotificationOutbox(AppDbContext db, NotificationContent content, TimeProvider clock)
    {
        _db = db;
        _content = content;
        _clock = clock;
    }

    public void Add(NotificationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var m = request.Message;
        _db.Notifications.Add(new Notification(
            request.UserId, request.Type, NotificationChannel.Email, m.ToAddress, m.ToName, m.Subject, _content.Protect(m), _clock.GetUtcNow()));
    }

    public async Task SendAsync(NotificationRequest request, CancellationToken cancellationToken)
    {
        Add(request);
        await _db.SaveChangesAsync(cancellationToken);
    }
}
