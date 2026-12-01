using EventFlow.Domain.Common;

namespace EventFlow.Domain.Notifications;

public enum NotificationChannel
{
    Email,

    /// <summary>The in-app inbox (Phase 8.3): delivered as soon as it is saved.</summary>
    InApp,
}

public enum NotificationStatus
{
    /// <summary>Waiting for its (next) delivery attempt.</summary>
    Pending,

    Sent,

    /// <summary>Gave up: a permanent failure, or every attempt the retry policy allows has failed (FR-NTF-07).</summary>
    Failed,
}

/// <summary>
/// The bounded retry policy (FR-NTF-07): the wait after each failed attempt grows, and after the last
/// one the notification is given up. A permanent failure (the address does not exist) is not retried.
/// </summary>
public static class NotificationRetryPolicy
{
    /// <summary>Waits after failed attempts 1, 2, 3…: a few hours of trying in all.</summary>
    public static readonly IReadOnlyList<TimeSpan> Delays =
    [
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(15),
        TimeSpan.FromHours(1),
        TimeSpan.FromHours(3),
    ];

    /// <summary>One first try plus one retry per delay.</summary>
    public static int MaxAttempts => Delays.Count + 1;

    /// <summary>How long one sender holds a claimed notification before another may take it over.</summary>
    public static readonly TimeSpan ClaimLease = TimeSpan.FromMinutes(2);

    /// <summary>
    /// The wait after <paramref name="failedAttempts"/> failures, with up to ±10% jitter so a burst of
    /// failures (a mail server outage) does not retry all at once; null when there is no attempt left.
    /// </summary>
    public static TimeSpan? DelayAfter(int failedAttempts, double jitter)
    {
        if (failedAttempts < 1 || failedAttempts > Delays.Count)
        {
            return null;
        }
        var factor = 1 + (Math.Clamp(jitter, -1, 1) * 0.1);
        return TimeSpan.FromTicks((long)(Delays[failedAttempts - 1].Ticks * factor));
    }
}

/// <summary>
/// One message to one person (PRD §12.7). Saved in the same unit of work as the change that caused
/// it, then delivered in the background (FR-NTF-06), so a slow or failing mail server never blocks or
/// undoes a booking. The content may carry secrets (a password-reset link), so it is kept encrypted
/// (ProtectedContent) only until delivery succeeds or is given up, then erased; the subject stays
/// for the record.
/// </summary>
public sealed class Notification : IConcurrencyStamped
{
    public const int TypeMaxLength = 100;
    public const int AddressMaxLength = 256;
    public const int NameMaxLength = 100;
    public const int SubjectMaxLength = 200;
    public const int ErrorMaxLength = 500;
    public const int BodyMaxLength = 500;
    public const int LinkMaxLength = 300;

    /// <summary>The recipient "address" of inbox entries: the account itself.</summary>
    public const string InboxAddress = "inbox";

    private readonly List<NotificationDeliveryAttempt> _attempts = [];

    private Notification()
    {
        // for EF Core
    }

    /// <summary>An email, to be delivered in the background.</summary>
    public Notification(
        Guid? userId, string type, string recipientAddress, string? recipientName, string subject, string protectedContent, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        ArgumentException.ThrowIfNullOrWhiteSpace(recipientAddress);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        ArgumentException.ThrowIfNullOrWhiteSpace(protectedContent);
        UserId = userId;
        Type = type.Length <= TypeMaxLength ? type : throw new ArgumentException("Type is too long.", nameof(type));
        Channel = NotificationChannel.Email;
        RecipientAddress = recipientAddress.Trim();
        RecipientName = Clip(recipientName?.Trim(), NameMaxLength);
        Subject = Clip(subject.Trim(), SubjectMaxLength)!;
        ProtectedContent = protectedContent;
        CreatedAtUtc = now;
        Status = NotificationStatus.Pending;
        NextAttemptAtUtc = now;
    }

    /// <summary>
    /// An entry in the person's in-app inbox (FR-NTF-08): delivered as soon as it is saved, unread until
    /// they open it. Plain text by design: inbox entries never carry secrets (account emails have none).
    /// </summary>
    public static Notification InApp(Guid userId, string type, string title, string body, string? link, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(body);
        if (link is not null && (!link.StartsWith('/') || link.StartsWith("//", StringComparison.Ordinal)))
        {
            throw new ArgumentException("An inbox link is a path within the app, e.g. /bookings/….", nameof(link));
        }
        return new Notification
        {
            UserId = userId,
            Type = type.Length <= TypeMaxLength ? type : throw new ArgumentException("Type is too long.", nameof(type)),
            Channel = NotificationChannel.InApp,
            RecipientAddress = InboxAddress,
            Subject = Clip(title.Trim(), SubjectMaxLength)!,
            Body = Clip(body.Trim(), BodyMaxLength),
            Link = link is null ? null : Clip(link, LinkMaxLength),
            CreatedAtUtc = now,
            Status = NotificationStatus.Sent,
            SentAtUtc = now,
        };
    }

    public Guid Id { get; private set; } = Guid.NewGuid();

    /// <summary>The account it is for; null for someone without one (an attendee named by the booker).</summary>
    public Guid? UserId { get; private set; }

    /// <summary>What it is about, e.g. "account.verify_email", "booking.confirmed".</summary>
    public string Type { get; private set; } = string.Empty;

    public NotificationChannel Channel { get; private set; }

    public string RecipientAddress { get; private set; } = string.Empty;

    public string? RecipientName { get; private set; }

    public string Subject { get; private set; } = string.Empty;

    /// <summary>The encrypted body; null once delivered or given up.</summary>
    public string? ProtectedContent { get; private set; }

    public NotificationStatus Status { get; private set; }

    public int AttemptCount { get; private set; }

    /// <summary>When the next delivery attempt is due (Pending only).</summary>
    public DateTimeOffset? NextAttemptAtUtc { get; private set; }

    /// <summary>A sender has claimed it until then (so two instances never send it twice at once).</summary>
    public DateTimeOffset? ClaimedUntilUtc { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? SentAtUtc { get; private set; }

    public DateTimeOffset? FailedAtUtc { get; private set; }

    public string? LastError { get; private set; }

    /// <summary>In-app: the short text under the title.</summary>
    public string? Body { get; private set; }

    /// <summary>In-app: where opening it goes, a path within the app.</summary>
    public string? Link { get; private set; }

    /// <summary>In-app: when the person read it; null while unread.</summary>
    public DateTimeOffset? ReadAtUtc { get; private set; }

    public Guid ConcurrencyStamp { get; private set; } = Guid.NewGuid();

    public IReadOnlyList<NotificationDeliveryAttempt> Attempts => _attempts;

    public void RenewConcurrencyStamp() => ConcurrencyStamp = Guid.NewGuid();

    /// <summary>Marks an inbox entry read. Already read: keeps the first time.</summary>
    public bool MarkRead(DateTimeOffset now)
    {
        if (Channel != NotificationChannel.InApp || ReadAtUtc is not null)
        {
            return false;
        }
        ReadAtUtc = now;
        return true;
    }

    public bool IsDue(DateTimeOffset now) =>
        Status == NotificationStatus.Pending && NextAttemptAtUtc <= now && (ClaimedUntilUtc is null || ClaimedUntilUtc <= now);

    /// <summary>
    /// Takes the notification for one delivery attempt. Saved with a version check, so of two senders
    /// claiming at once only one succeeds; a sender that dies lets its claim lapse after the lease.
    /// </summary>
    public bool TryClaim(DateTimeOffset now)
    {
        if (!IsDue(now))
        {
            return false;
        }
        ClaimedUntilUtc = now + NotificationRetryPolicy.ClaimLease;
        return true;
    }

    /// <summary>The provider accepted the message.</summary>
    public NotificationDeliveryAttempt RecordDelivered(string provider, DateTimeOffset startedAt, DateTimeOffset now)
    {
        var attempt = Attempt(provider, succeeded: true, error: null, startedAt, now);
        Status = NotificationStatus.Sent;
        SentAtUtc = now;
        NextAttemptAtUtc = null;
        ClaimedUntilUtc = null;
        LastError = null;
        ProtectedContent = null;
        return attempt;
    }

    /// <summary>
    /// The attempt failed: try again after the policy's wait, or give up (permanent failure, or no
    /// attempt left), erasing the content.
    /// </summary>
    public NotificationDeliveryAttempt RecordFailed(string provider, string error, bool permanent, double jitter, DateTimeOffset startedAt, DateTimeOffset now)
    {
        var attempt = Attempt(provider, succeeded: false, error, startedAt, now);
        LastError = attempt.Error;
        ClaimedUntilUtc = null;
        var wait = permanent ? null : NotificationRetryPolicy.DelayAfter(AttemptCount, jitter);
        if (wait is { } delay)
        {
            NextAttemptAtUtc = now + delay;
        }
        else
        {
            GiveUp(now);
        }
        return attempt;
    }

    /// <summary>The content can no longer be read (keys lost): nothing can ever be sent.</summary>
    public void GiveUp(string reason, DateTimeOffset now)
    {
        LastError = Clip(reason, ErrorMaxLength);
        GiveUp(now);
    }

    private void GiveUp(DateTimeOffset now)
    {
        Status = NotificationStatus.Failed;
        FailedAtUtc = now;
        NextAttemptAtUtc = null;
        ClaimedUntilUtc = null;
        ProtectedContent = null;
    }

    private NotificationDeliveryAttempt Attempt(string provider, bool succeeded, string? error, DateTimeOffset startedAt, DateTimeOffset now)
    {
        if (Status != NotificationStatus.Pending)
        {
            throw new InvalidOperationException($"A {Status} notification is not being delivered.");
        }
        AttemptCount++;
        var attempt = new NotificationDeliveryAttempt(Id, provider, AttemptCount, succeeded, Clip(error, ErrorMaxLength), startedAt, now);
        _attempts.Add(attempt);
        return attempt;
    }

    private static string? Clip(string? value, int max) => value is null || value.Length <= max ? value : value[..max];
}

/// <summary>One try at delivering a notification (PRD §12.7), kept as its delivery history.</summary>
public sealed class NotificationDeliveryAttempt
{
    public const int ProviderMaxLength = 50;

    private NotificationDeliveryAttempt()
    {
        // for EF Core
    }

    internal NotificationDeliveryAttempt(
        Guid notificationId, string provider, int attemptNumber, bool succeeded, string? error, DateTimeOffset startedAt, DateTimeOffset now)
    {
        NotificationId = notificationId;
        Provider = provider;
        AttemptNumber = attemptNumber;
        Succeeded = succeeded;
        Error = error;
        AttemptedAtUtc = startedAt;
        DurationMs = (int)Math.Clamp((now - startedAt).TotalMilliseconds, 0, int.MaxValue);
    }

    public Guid Id { get; private set; } = Guid.NewGuid();

    public Guid NotificationId { get; private set; }

    public string Provider { get; private set; } = string.Empty;

    public int AttemptNumber { get; private set; }

    public bool Succeeded { get; private set; }

    /// <summary>What went wrong, without message content or credentials.</summary>
    public string? Error { get; private set; }

    public DateTimeOffset AttemptedAtUtc { get; private set; }

    public int DurationMs { get; private set; }
}
