using System.Security.Cryptography;
using EventFlow.Application.Common.Email;
using EventFlow.Application.Notifications;
using EventFlow.Domain.Notifications;
using EventFlow.Infrastructure.Persistence;
using MailKit;
using MailKit.Net.Smtp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace EventFlow.Infrastructure.Notifications;

/// <summary>
/// Sends due notifications, at least once each: a notification is claimed (a version-checked save,
/// so two API instances never both take it), sent outside any transaction, and its attempt recorded.
/// A sender that dies mid-send lets the claim lapse, so the message is retried rather than lost.
/// </summary>
public sealed class NotificationDispatcher : INotificationDispatcher
{
    public const string Provider = "smtp";

    private readonly AppDbContext _db;
    private readonly IEmailSender _email;
    private readonly NotificationContent _content;
    private readonly TimeProvider _clock;
    private readonly ILogger<NotificationDispatcher> _logger;

    public NotificationDispatcher(
        AppDbContext db, IEmailSender email, NotificationContent content, TimeProvider clock, ILogger<NotificationDispatcher> logger)
    {
        _db = db;
        _email = email;
        _content = content;
        _clock = clock;
        _logger = logger;
    }

    public async Task<int> DeliverDueAsync(int batchSize, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        var now = _clock.GetUtcNow();
        var due = await _db.Notifications.AsNoTracking()
            .Where(n => n.Status == NotificationStatus.Pending && n.Channel == NotificationChannel.Email
                && n.NextAttemptAtUtc <= now && (n.ClaimedUntilUtc == null || n.ClaimedUntilUtc <= now))
            .OrderBy(n => n.NextAttemptAtUtc)
            .Select(n => n.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        var tried = 0;
        foreach (var id in due)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await ClaimAsync(id, cancellationToken) is { } notification)
            {
                await DeliverAsync(notification, cancellationToken);
                tried++;
            }
        }
        return tried;
    }

    private async Task<Notification?> ClaimAsync(Guid id, CancellationToken cancellationToken)
    {
        _db.ChangeTracker.Clear();
        var notification = await _db.Notifications.SingleOrDefaultAsync(n => n.Id == id, cancellationToken);
        if (notification is null || !notification.TryClaim(_clock.GetUtcNow()))
        {
            return null;
        }
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            return notification;
        }
        catch (DbUpdateConcurrencyException)
        {
            return null; // another sender took it
        }
    }

    private async Task DeliverAsync(Notification notification, CancellationToken cancellationToken)
    {
        var started = _clock.GetUtcNow();
        string? failure = null;
        var permanent = false;
        try
        {
            var (text, html, images) = _content.Unprotect(notification.ProtectedContent!);
            await _email.SendAsync(
                new EmailMessage(notification.RecipientAddress, notification.RecipientName, notification.Subject, text, html, images),
                cancellationToken);
        }
        catch (CryptographicException)
        {
            // The keys that encrypted it are gone: it can never be sent.
            _logger.LogError("Notification {NotificationId} ({Type}) cannot be read any more and is given up", notification.Id, notification.Type);
            notification.GiveUp("The message content could no longer be decrypted.", _clock.GetUtcNow());
            await SaveOutcomeAsync(notification);
            return;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            permanent = IsPermanent(ex);
            failure = Describe(ex);
        }

        var now = _clock.GetUtcNow();
        if (failure is null)
        {
            notification.RecordDelivered(Provider, started, now);
            _logger.LogInformation("Sent {Type} notification {NotificationId} (attempt {Attempt})",
                notification.Type, notification.Id, notification.AttemptCount);
        }
        else
        {
            notification.RecordFailed(Provider, failure, permanent, (Random.Shared.NextDouble() * 2) - 1, started, now);
            if (notification.Status == NotificationStatus.Failed)
            {
                _logger.LogError("Gave up on {Type} notification {NotificationId} after {Attempts} attempt(s): {Error}",
                    notification.Type, notification.Id, notification.AttemptCount, failure);
            }
            else
            {
                _logger.LogWarning("Attempt {Attempt} to send {Type} notification {NotificationId} failed ({Error}); next try at {Next:u}",
                    notification.AttemptCount, notification.Type, notification.Id, failure, notification.NextAttemptAtUtc);
            }
        }
        await SaveOutcomeAsync(notification);
    }

    private async Task SaveOutcomeAsync(Notification notification)
    {
        // The message went out (or not): record it even if the host is stopping.
        await _db.SaveChangesAsync(CancellationToken.None);
        _db.ChangeTracker.Clear();
        _logger.LogDebug("Recorded attempt {Attempt} of notification {NotificationId}", notification.AttemptCount, notification.Id);
    }

    /// <summary>The mail server refused the message for good (unknown mailbox, invalid address): retrying cannot help.</summary>
    private static bool IsPermanent(Exception ex) => ex switch
    {
        SmtpCommandException smtp => (int)smtp.StatusCode >= 500
            && smtp.ErrorCode is SmtpErrorCode.RecipientNotAccepted or SmtpErrorCode.MessageNotAccepted,
        ParseException => true,
        _ => false,
    };

    /// <summary>What happened, without the message itself.</summary>
    private static string Describe(Exception ex) => ex switch
    {
        SmtpCommandException smtp => $"SMTP {(int)smtp.StatusCode} {smtp.ErrorCode}: {smtp.Message}",
        SmtpProtocolException or ServiceNotConnectedException or ServiceNotAuthenticatedException => $"{ex.GetType().Name}: {ex.Message}",
        _ => $"{ex.GetType().Name}: {ex.Message}",
    };
}
