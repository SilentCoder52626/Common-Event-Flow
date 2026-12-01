using EventFlow.Application.Common.Email;
using EventFlow.Application.Notifications;

namespace EventFlow.UnitTests.TestDoubles;

/// <summary>
/// For tests about what is sent, not how: hands each queued email straight to the email sender. The
/// real outbox and its retries are tested on their own (NotificationOutboxTests).
/// </summary>
public sealed class InlineNotificationOutbox(IEmailSender sender) : INotificationOutbox
{
    public List<NotificationRequest> Queued { get; } = [];

    public void Add(NotificationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        Queued.Add(request);
        sender.SendAsync(request.Message, CancellationToken.None).GetAwaiter().GetResult();
    }

    public Task SendAsync(NotificationRequest request, CancellationToken cancellationToken)
    {
        Add(request);
        return Task.CompletedTask;
    }
}
