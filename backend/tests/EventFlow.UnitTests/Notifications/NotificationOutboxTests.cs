using EventFlow.Application.Common.Email;
using EventFlow.Application.Identity;
using EventFlow.Application.Notifications;
using EventFlow.Domain.Notifications;
using EventFlow.Infrastructure.Notifications;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using MailKit.Net.Smtp;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace EventFlow.UnitTests.Notifications;

/// <summary>The notification outbox and its sender: queued with the change, delivered with bounded retries (Phase 8.1).</summary>
public sealed class NotificationOutboxTests : IAsyncDisposable
{
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly IdentityTestHost _host = new(realOutbox: true);
    private readonly Scripted _mail = new();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private AppDbContext Db => _host.Get<AppDbContext>();

    /// <summary>A mail server whose next answers can be scripted: null delivers, an exception fails.</summary>
    private sealed class Scripted : IEmailSender
    {
        public Queue<Exception?> Answers { get; } = new();

        public Exception? Always { get; set; }

        public List<EmailMessage> Delivered { get; } = [];

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            var failure = Answers.Count > 0 ? Answers.Dequeue() : Always;
            if (failure is not null)
            {
                throw failure;
            }
            Delivered.Add(message);
            return Task.CompletedTask;
        }
    }

    private NotificationContent Content => _host.Get<NotificationContent>();

    private NotificationDispatcher Dispatcher(IEmailSender? sender = null, NotificationContent? content = null) =>
        new(Db, sender ?? _mail, content ?? Content, _host.Clock, NullLogger<NotificationDispatcher>.Instance);

    private static EmailMessage Message(string link = "https://events.example.test/reset-password?token=s3cret-token") =>
        new("asha@example.com", "Asha Rai", "Reset your password", $"Reset: {link}", $"<a href=\"{link}\">Reset</a>");

    private async Task<Notification> QueuedAsync(EmailMessage? message = null)
    {
        await _host.Get<INotificationOutbox>().SendAsync(new NotificationRequest(null, NotificationTypes.ResetPassword, message ?? Message()), None);
        return await Db.Notifications.AsNoTracking().SingleAsync();
    }

    private async Task<Notification> ReloadAsync(Guid id) =>
        await Db.Notifications.AsNoTracking().Include(n => n.Attempts).SingleAsync(n => n.Id == id);

    // ---- Queueing -----------------------------------------------------------------------------------

    [Fact]
    public async Task A_queued_email_joins_the_callers_unit_of_work_and_its_secrets_are_encrypted()
    {
        _host.Get<INotificationOutbox>().Add(new NotificationRequest(null, NotificationTypes.ResetPassword, Message()));
        (await Db.Notifications.AsNoTracking().AnyAsync()).Should().BeFalse("nothing is saved until the caller saves");

        await Db.SaveChangesAsync();
        var queued = await Db.Notifications.AsNoTracking().SingleAsync();

        queued.Should().Match<Notification>(n =>
            n.Status == NotificationStatus.Pending && n.Type == "account.reset_password" && n.Subject == "Reset your password"
            && n.RecipientAddress == "asha@example.com" && n.AttemptCount == 0 && n.NextAttemptAtUtc == _host.Clock.Now);
        queued.ProtectedContent.Should().NotContain("s3cret-token").And.NotContain("Reset:");
        Content.Unprotect(queued.ProtectedContent!).Text.Should().Contain("s3cret-token");
    }

    // ---- Delivering ---------------------------------------------------------------------------------

    [Fact]
    public async Task A_due_email_is_sent_once_recorded_and_its_content_erased()
    {
        var queued = await QueuedAsync();

        (await Dispatcher().DeliverDueAsync(10, None)).Should().Be(1);
        (await Dispatcher().DeliverDueAsync(10, None)).Should().Be(0, "sent: nothing left to do");

        _mail.Delivered.Should().ContainSingle().Which.Should().Be(Message());
        var sent = await ReloadAsync(queued.Id);
        sent.Should().Match<Notification>(n => n.Status == NotificationStatus.Sent && n.SentAtUtc == _host.Clock.Now
            && n.ProtectedContent == null && n.AttemptCount == 1 && n.ClaimedUntilUtc == null);
        sent.Attempts.Should().ContainSingle().Which.Should().Match<NotificationDeliveryAttempt>(a =>
            a.Succeeded && a.AttemptNumber == 1 && a.Provider == "smtp" && a.Error == null);
    }

    [Fact]
    public async Task A_failed_attempt_is_logged_and_retried_after_a_wait()
    {
        var queued = await QueuedAsync();
        _mail.Answers.Enqueue(new InvalidOperationException("Connection refused."));

        await Dispatcher().DeliverDueAsync(10, None);
        var waiting = await ReloadAsync(queued.Id);
        waiting.Should().Match<Notification>(n => n.Status == NotificationStatus.Pending && n.AttemptCount == 1
            && n.LastError == "InvalidOperationException: Connection refused." && n.ProtectedContent != null);
        (waiting.NextAttemptAtUtc!.Value - _host.Clock.Now).Should().BeCloseTo(TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(6));

        _host.Clock.Now += TimeSpan.FromSeconds(30);
        (await Dispatcher().DeliverDueAsync(10, None)).Should().Be(0, "not due yet");
        _host.Clock.Now += TimeSpan.FromSeconds(40);
        (await Dispatcher().DeliverDueAsync(10, None)).Should().Be(1);

        var sent = await ReloadAsync(queued.Id);
        sent.Status.Should().Be(NotificationStatus.Sent);
        sent.Attempts.OrderBy(a => a.AttemptNumber).Select(a => a.Succeeded).Should().Equal(false, true);
        _mail.Delivered.Should().ContainSingle();
    }

    [Fact]
    public async Task Retries_are_bounded_and_waits_grow_until_the_email_is_given_up()
    {
        var queued = await QueuedAsync();
        _mail.Always = new InvalidOperationException("Mail server down.");
        var waits = new List<TimeSpan>();

        for (var i = 0; i < 10; i++)
        {
            await Dispatcher().DeliverDueAsync(10, None);
            var n = await ReloadAsync(queued.Id);
            if (n.NextAttemptAtUtc is not { } next)
            {
                break;
            }
            waits.Add(next - _host.Clock.Now);
            _host.Clock.Now = next;
        }

        var failed = await ReloadAsync(queued.Id);
        failed.Should().Match<Notification>(n => n.Status == NotificationStatus.Failed && n.FailedAtUtc == _host.Clock.Now
            && n.ProtectedContent == null && n.AttemptCount == NotificationRetryPolicy.MaxAttempts && n.LastError == "InvalidOperationException: Mail server down.");
        failed.Attempts.Should().HaveCount(6).And.OnlyContain(a => !a.Succeeded);
        waits.Should().HaveCount(5);
        waits.Zip(NotificationRetryPolicy.Delays).Should().OnlyContain(p => Math.Abs((p.First - p.Second).TotalSeconds) <= p.Second.TotalSeconds * 0.1 + 0.001);
        _mail.Delivered.Should().BeEmpty();

        _host.Clock.Now += TimeSpan.FromDays(1);
        (await Dispatcher().DeliverDueAsync(10, None)).Should().Be(0, "a given-up email is not tried again");
    }

    [Fact]
    public async Task A_permanent_refusal_is_not_retried()
    {
        var queued = await QueuedAsync();
        _mail.Answers.Enqueue(new SmtpCommandException(SmtpErrorCode.RecipientNotAccepted, SmtpStatusCode.MailboxUnavailable, "Mailbox unavailable"));

        await Dispatcher().DeliverDueAsync(10, None);

        (await ReloadAsync(queued.Id)).Should().Match<Notification>(n =>
            n.Status == NotificationStatus.Failed && n.AttemptCount == 1 && n.LastError!.StartsWith("SMTP 550 RecipientNotAccepted", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_temporary_SMTP_refusal_is_retried()
    {
        var queued = await QueuedAsync();
        _mail.Answers.Enqueue(new SmtpCommandException(SmtpErrorCode.RecipientNotAccepted, SmtpStatusCode.MailboxBusy, "Try again later"));

        await Dispatcher().DeliverDueAsync(10, None);

        (await ReloadAsync(queued.Id)).Status.Should().Be(NotificationStatus.Pending);
    }

    [Fact]
    public async Task A_claimed_email_is_left_alone_until_the_claim_lapses()
    {
        var queued = await QueuedAsync();
        // Another sender claimed it and then died before recording anything.
        var tracked = await Db.Notifications.SingleAsync(n => n.Id == queued.Id);
        tracked.TryClaim(_host.Clock.Now).Should().BeTrue();
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();

        (await Dispatcher().DeliverDueAsync(10, None)).Should().Be(0);
        _host.Clock.Now += NotificationRetryPolicy.ClaimLease;
        (await Dispatcher().DeliverDueAsync(10, None)).Should().Be(1, "the abandoned claim lapsed, so the email is not lost");
        _mail.Delivered.Should().ContainSingle();
    }

    [Fact]
    public async Task Content_that_can_no_longer_be_decrypted_is_given_up_without_sending()
    {
        var queued = await QueuedAsync();
        var otherKeys = new NotificationContent(new EphemeralDataProtectionProvider());

        await Dispatcher(content: otherKeys).DeliverDueAsync(10, None);

        (await ReloadAsync(queued.Id)).Should().Match<Notification>(n =>
            n.Status == NotificationStatus.Failed && n.ProtectedContent == null && n.LastError == "The message content could no longer be decrypted.");
        _mail.Delivered.Should().BeEmpty();
    }

    [Fact]
    public async Task Due_emails_go_oldest_first_in_batches()
    {
        for (var i = 1; i <= 3; i++)
        {
            await _host.Get<INotificationOutbox>().SendAsync(
                new NotificationRequest(null, NotificationTypes.VerifyEmail, Message() with { ToAddress = $"person{i}@example.com" }), None);
            _host.Clock.Now += TimeSpan.FromSeconds(1);
        }

        (await Dispatcher().DeliverDueAsync(2, None)).Should().Be(2);
        (await Dispatcher().DeliverDueAsync(2, None)).Should().Be(1);
        _mail.Delivered.Select(m => m.ToAddress).Should().Equal("person1@example.com", "person2@example.com", "person3@example.com");
    }

    [Fact]
    public async Task Account_emails_are_queued_and_delivered_by_the_sender()
    {
        await _host.SeedAsync();
        await _host.Identity.RegisterAsync(new RegisterUserCommand("Asha Rai", "asha@example.com", IdentityTestHost.ValidPassword), None);
        _host.Email.Sent.Should().BeEmpty("nothing is sent while the person waits");

        var queued = await Db.Notifications.AsNoTracking().SingleAsync();
        queued.Type.Should().Be(NotificationTypes.VerifyEmail);
        (await Dispatcher(_host.Email).DeliverDueAsync(10, None)).Should().Be(1);

        TestEmailSender.ParseLink(_host.Email.LastTo("asha@example.com")).UserId.Should().Be(queued.UserId!.Value);
    }

    // ---- The policy ---------------------------------------------------------------------------------

    [Fact]
    public void The_retry_policy_allows_six_attempts_over_a_few_hours_with_bounded_jitter()
    {
        NotificationRetryPolicy.MaxAttempts.Should().Be(6);
        NotificationRetryPolicy.DelayAfter(1, 0).Should().Be(TimeSpan.FromMinutes(1));
        NotificationRetryPolicy.DelayAfter(5, 0).Should().Be(TimeSpan.FromHours(3));
        NotificationRetryPolicy.DelayAfter(1, 1).Should().Be(TimeSpan.FromSeconds(66));
        NotificationRetryPolicy.DelayAfter(1, -1).Should().Be(TimeSpan.FromSeconds(54));
        NotificationRetryPolicy.DelayAfter(1, 7).Should().Be(TimeSpan.FromSeconds(66), "jitter is clamped");
        NotificationRetryPolicy.DelayAfter(6, 0).Should().BeNull("no attempt left");
        NotificationRetryPolicy.DelayAfter(0, 0).Should().BeNull();
    }

    [Fact]
    public void An_inbox_entry_is_delivered_when_it_is_saved_and_links_only_within_the_app()
    {
        var entry = Notification.InApp(Guid.NewGuid(), "booking.confirmed", "Booked", "You are booked.", "/bookings/1", _host.Clock.Now);

        entry.Should().Match<Notification>(n => n.Channel == NotificationChannel.InApp && n.Status == NotificationStatus.Sent
            && n.NextAttemptAtUtc == null && !n.IsDue(_host.Clock.Now) && n.ProtectedContent == null && n.ReadAtUtc == null);
        entry.MarkRead(_host.Clock.Now).Should().BeTrue();
        entry.MarkRead(_host.Clock.Now.AddMinutes(1)).Should().BeFalse("read once, the first time is kept");
        entry.ReadAtUtc.Should().Be(_host.Clock.Now);

        foreach (var link in new[] { "https://evil.example/", "//evil.example/x", "bookings/1" })
        {
            var act = () => Notification.InApp(Guid.NewGuid(), "booking.confirmed", "Booked", "x", link, _host.Clock.Now);
            act.Should().Throw<ArgumentException>();
        }
    }
}
