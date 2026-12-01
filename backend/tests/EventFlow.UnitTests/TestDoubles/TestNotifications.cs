using EventFlow.Infrastructure.Email;
using EventFlow.Infrastructure.Notifications;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EventFlow.UnitTests.TestDoubles;

/// <summary>The real booking emails, handed straight to the host's <see cref="IdentityTestHost.Email"/> (no queue).</summary>
public static class TestNotifications
{
    public const string Web = "https://events.example.test";

    public static BookingNotifications For(IdentityTestHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        return new BookingNotifications(
            host.Db, new InlineNotificationOutbox(host.Email), Options.Create(new AppUrlOptions { WebBaseUrl = Web }), TestTickets.Tokens(),
            NullLogger<BookingNotifications>.Instance);
    }
}
