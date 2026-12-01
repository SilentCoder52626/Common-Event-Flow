using EventFlow.Application.Common;

namespace EventFlow.Application.Notifications;

/// <summary>The signed-in person's in-app notifications (FR-NTF-08). Nobody sees or marks anyone else's.</summary>
public interface IInboxService
{
    /// <summary>Newest first, optionally unread only, with the unread count.</summary>
    Task<InboxPage> ListAsync(Guid userId, PageRequest page, bool unreadOnly, CancellationToken cancellationToken);

    /// <summary>How many are unread (for the bell); cheap enough to ask often.</summary>
    Task<int> UnreadCountAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Marks one read (NOT_FOUND for anyone else's). Already read: unchanged.</summary>
    Task<InboxItemView> MarkReadAsync(Guid userId, Guid notificationId, CancellationToken cancellationToken);

    /// <summary>Marks every unread one read; returns how many changed.</summary>
    Task<int> MarkAllReadAsync(Guid userId, CancellationToken cancellationToken);
}

public sealed record InboxItemView(Guid Id, string Type, string Title, string Body, string? Link, DateTimeOffset CreatedAtUtc, DateTimeOffset? ReadAtUtc);

public sealed record InboxPage(PagedResult<InboxItemView> Items, int UnreadCount);
