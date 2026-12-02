using EventFlow.Application.Admin;
using EventFlow.Application.Common.Email;
using EventFlow.Application.Notifications;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Payments;
using EventFlow.Domain.Ticketing;
using EventFlow.Infrastructure.Email;
using EventFlow.Infrastructure.Persistence;
using EventFlow.Infrastructure.Ticketing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Notifications;

/// <summary>
/// The emails about bookings, payments and events (FR-NTF-02..05). Each method adds its emails to the
/// caller's unit of work through the outbox, so they are saved with the change they describe and
/// delivered in the background. Composing an email never fails the change itself: any problem is
/// logged and that email skipped.
/// </summary>
public sealed class BookingNotifications
{
    /// <summary>Bookings whose holders hear about the event's cancellation or changes.</summary>
    private static readonly BookingStatus[] Holding = [BookingStatus.Confirmed, BookingStatus.PendingPayment, BookingStatus.PaymentReview];

    private readonly AppDbContext _db;
    private readonly INotificationOutbox _outbox;
    private readonly AppUrlOptions _urls;
    private readonly TicketTokens _tokens;
    private readonly ILogger<BookingNotifications> _logger;

    public BookingNotifications(
        AppDbContext db, INotificationOutbox outbox, IOptions<AppUrlOptions> urls, TicketTokens tokens, ILogger<BookingNotifications> logger)
    {
        _db = db;
        _outbox = outbox;
        _urls = urls.Value;
        _tokens = tokens;
        _logger = logger;
    }

    private sealed record Person(Guid Id, string Name, string Email);

    private sealed record Context(Event Event, Person Booker, Person Organizer);

    // ---- Bookings -----------------------------------------------------------------------------------

    /// <summary>
    /// A booking is confirmed (free at once, or paid): the booker's confirmation, each other attendee's
    /// own ticket with its QR code, and the organizer's new-booking notice.
    /// </summary>
    public Task BookingConfirmedAsync(Booking booking, IReadOnlyList<IssuedTicket> tickets, Payment? payment, CancellationToken cancellationToken) =>
        SafelyAsync(NotificationTypes.BookingConfirmed, booking.Id, async () =>
        {
            var c = await ContextAsync(booking, cancellationToken);
            var attendees = await AttendeesAsync(booking, cancellationToken);
            var others = attendees.Where(a => !SameEmail(a.Email, c.Booker.Email)).ToList();

            var paragraphs = new List<string> { $"You are booked for {c.Event.Title}." };
            if (payment is not null)
            {
                paragraphs.Add($"We received your payment of {EmailText.Money(payment.Amount, payment.CurrencyCode)}.");
            }
            if (c.Event.Online is { JoinUrl: { } join } && c.Event.Mode != EventMode.Physical)
            {
                paragraphs.Add($"Join online ({c.Event.Online.Platform}): {join}");
            }
            var details = EventDetails(c.Event, booking).ToList();
            if (booking.TotalAmount > 0)
            {
                details.Add(new EmailDetail("Total", EmailText.Money(booking.TotalAmount, booking.CurrencyCode)));
            }
            Queue(c.Booker, NotificationTypes.BookingConfirmed, new EmailContent(
                $"Booking confirmed: {c.Event.Title}",
                paragraphs,
                new EmailAction("View your tickets", BookingLink(booking.Id)),
                details,
                others.Count > 0
                    ? "Each place has its own ticket with a QR code. The other people named on the booking get theirs by email."
                    : "Each place has its own ticket with a QR code, shown on your booking."));

            foreach (var group in others.GroupBy(a => a.Email.Trim().ToLowerInvariant()))
            {
                var mine = tickets.Where(t => group.Any(a => a.Id == t.AttendeeId)).ToList();
                if (mine.Count == 0)
                {
                    continue;
                }
                var first = group.First();
                Queue(new Person(Guid.Empty, first.FullName, first.Email), NotificationTypes.AttendeeTicket, new EmailContent(
                    mine.Count == 1 ? $"Your ticket for {c.Event.Title}" : $"Your tickets for {c.Event.Title}",
                    [$"{c.Booker.Name} booked {(mine.Count == 1 ? "a place" : $"{mine.Count} places")} for you at {c.Event.Title}."],
                    null,
                    [
                        new EmailDetail("When", EmailText.When(c.Event.StartsAtUtc, c.Event.EndsAtUtc, c.Event.TimeZoneId)),
                        new EmailDetail("Where", EmailText.Where(c.Event.Mode, c.Event.Venue, c.Event.Online)),
                        new EmailDetail("Booking", booking.PublicBookingNumber),
                    ],
                    "Show the QR code at the entrance; the code under it works too. Keep it to yourself: whoever holds it can use the place.",
                    mine.Select(Qr).ToList()), hasAccount: false);
            }

            Queue(c.Organizer, NotificationTypes.OrganizerNewBooking, new EmailContent(
                $"New booking for {c.Event.Title}",
                [$"{c.Booker.Name} booked {EmailText.Places(booking.Places)}{(booking.TotalAmount > 0 ? $" and paid {EmailText.Money(booking.TotalAmount, booking.CurrencyCode)}" : "")}."],
                new EmailAction("Open the event", OrganizerEventLink(c.Event.Id)),
                [new EmailDetail("Booking", booking.PublicBookingNumber), new EmailDetail("Places", PlacesSummary(booking))]));
        });

    /// <summary>
    /// A booking was cancelled: the booker's receipt (with the refund, if any), and the organizer's
    /// notice when the attendee cancelled.
    /// </summary>
    public Task BookingCancelledAsync(Booking booking, BookingActor by, Refund? refund, bool wasPaid, CancellationToken cancellationToken) =>
        SafelyAsync(NotificationTypes.BookingCancelled, booking.Id, async () =>
        {
            var c = await ContextAsync(booking, cancellationToken);
            var paragraphs = new List<string>
            {
                by == BookingActor.Organizer
                    ? $"The organizer cancelled your booking for {c.Event.Title}."
                    : $"Your booking for {c.Event.Title} is cancelled.",
            };
            if (by == BookingActor.Organizer && !string.IsNullOrWhiteSpace(booking.CancellationReason))
            {
                paragraphs.Add($"Their reason: {booking.CancellationReason}");
            }
            if (refund is not null)
            {
                paragraphs.Add($"A refund of {EmailText.Money(refund.Amount, refund.CurrencyCode)} is on its way to the account you paid with. We will email you when it is done.");
            }
            else if (wasPaid)
            {
                paragraphs.Add("Under this event's cancellation policy, there is no refund.");
            }
            Queue(c.Booker, NotificationTypes.BookingCancelled, new EmailContent(
                $"Booking cancelled: {c.Event.Title}",
                paragraphs,
                new EmailAction("View the booking", BookingLink(booking.Id)),
                [new EmailDetail("Booking", booking.PublicBookingNumber), new EmailDetail("Places", PlacesSummary(booking))],
                "Its tickets no longer admit anyone."));

            if (by == BookingActor.Attendee)
            {
                Queue(c.Organizer, NotificationTypes.OrganizerBookingCancelled, new EmailContent(
                    $"Booking cancelled for {c.Event.Title}",
                    [$"{c.Booker.Name} cancelled {EmailText.Places(booking.Places)}.{(refund is null ? "" : $" They are being refunded {EmailText.Money(refund.Amount, refund.CurrencyCode)}.")}"],
                    new EmailAction("Open the event", OrganizerEventLink(c.Event.Id)),
                    [new EmailDetail("Booking", booking.PublicBookingNumber)]));
            }
        });

    // ---- Payments -----------------------------------------------------------------------------------

    /// <summary>The provider declined the payment; the places are still held for a while.</summary>
    public Task PaymentFailedAsync(Booking booking, Payment payment, CancellationToken cancellationToken) =>
        SafelyAsync(NotificationTypes.PaymentFailed, booking.Id, async () =>
        {
            var c = await ContextAsync(booking, cancellationToken);
            var held = booking.ExpiresAtUtc is { } until && booking.Status == BookingStatus.PendingPayment
                ? $" Your places are held until {EmailText.At(until, c.Event.TimeZoneId)}; you can try again before then."
                : string.Empty;
            Queue(c.Booker, NotificationTypes.PaymentFailed, new EmailContent(
                $"Payment not completed: {c.Event.Title}",
                [$"Your payment of {EmailText.Money(payment.Amount, payment.CurrencyCode)} did not go through{(payment.FailureMessage is { } why ? $": {why}" : ".")}{held}"],
                new EmailAction("Pay for your booking", BookingLink(booking.Id)),
                [new EmailDetail("Booking", booking.PublicBookingNumber)],
                "No money was taken for this attempt."));
        });

    /// <summary>What the provider reports does not match what was due: a person checks it.</summary>
    public Task PaymentUnderReviewAsync(Booking booking, Payment payment, CancellationToken cancellationToken) =>
        SafelyAsync(NotificationTypes.PaymentUnderReview, booking.Id, async () =>
        {
            var c = await ContextAsync(booking, cancellationToken);
            Queue(c.Booker, NotificationTypes.PaymentUnderReview, new EmailContent(
                $"We are checking your payment: {c.Event.Title}",
                [
                    "Your payment needs a closer look before your booking can be confirmed (for example, the amount received did not match what was due).",
                    "You do not need to pay again. We will email you as soon as it is settled.",
                ],
                new EmailAction("View the booking", BookingLink(booking.Id)),
                [new EmailDetail("Booking", booking.PublicBookingNumber), new EmailDetail("Payment", EmailText.Money(payment.Amount, payment.CurrencyCode))]));
        });

    /// <summary>Money arrived after the hold ended and could not be honoured: it is all going back.</summary>
    public Task LatePaymentRefundingAsync(Booking booking, Refund refund, string reason, CancellationToken cancellationToken) =>
        SafelyAsync(NotificationTypes.LatePaymentRefunded, booking.Id, async () =>
        {
            var c = await ContextAsync(booking, cancellationToken);
            Queue(c.Booker, NotificationTypes.LatePaymentRefunded, new EmailContent(
                $"Your payment is being refunded: {c.Event.Title}",
                [
                    $"Your payment arrived after your places' hold had ended, and {reason.TrimEnd('.')}.",
                    $"So your booking could not be confirmed, and the full {EmailText.Money(refund.Amount, refund.CurrencyCode)} is going back to the account you paid with. We will email you when the refund is done.",
                ],
                new EmailAction("View the booking", BookingLink(booking.Id)),
                [new EmailDetail("Booking", booking.PublicBookingNumber)]));
        });

    /// <summary>The provider finished a refund.</summary>
    public Task RefundCompletedAsync(Refund refund, CancellationToken cancellationToken) =>
        SafelyAsync(NotificationTypes.RefundCompleted, refund.BookingId, async () =>
        {
            var booking = await _db.Bookings.AsNoTracking().Include(b => b.Items).SingleAsync(b => b.Id == refund.BookingId, cancellationToken);
            var c = await ContextAsync(booking, cancellationToken);
            Queue(c.Booker, NotificationTypes.RefundCompleted, new EmailContent(
                $"Refund completed: {EmailText.Money(refund.Amount, refund.CurrencyCode)}",
                [$"Your refund of {EmailText.Money(refund.Amount, refund.CurrencyCode)} for {c.Event.Title} is done. It can take a few days to show on your account."],
                new EmailAction("View the booking", BookingLink(booking.Id)),
                [new EmailDetail("Booking", booking.PublicBookingNumber), new EmailDetail("Reason", refund.Reason)]));
        });

    // ---- Events (to everyone holding a booking) -----------------------------------------------------

    /// <summary>The event was cancelled (FR-NTF-04): one email per person holding bookings.</summary>
    public Task EventCancelledAsync(Event evt, CancellationToken cancellationToken) =>
        EventCancelledAsync(evt, byPlatform: false, cancellationToken);

    /// <summary>
    /// The event was cancelled, by its organizer or, with <paramref name="byPlatform"/>, removed by an
    /// administrator (FR-ADM-03): one email per person holding bookings.
    /// </summary>
    public Task EventCancelledAsync(Event evt, bool byPlatform, CancellationToken cancellationToken) =>
        SafelyAsync(NotificationTypes.EventCancelled, evt.Id, async () =>
        {
            var by = byPlatform ? "The CommonEventFlow team" : await OrganizerNameAsync(evt, cancellationToken);
            foreach (var (person, numbers) in await HoldersAsync(evt.Id, cancellationToken))
            {
                var paragraphs = new List<string> { $"{by} has cancelled {evt.Title}, which was due on {EmailText.When(evt.StartsAtUtc, evt.EndsAtUtc, evt.TimeZoneId)}." };
                if (!string.IsNullOrWhiteSpace(evt.CancellationReason))
                {
                    paragraphs.Add(byPlatform ? $"The reason: {evt.CancellationReason}" : $"Their message: {evt.CancellationReason}");
                }
                paragraphs.Add("Your tickets no longer admit anyone. If you paid, the refund follows in a separate email.");
                Queue(person, NotificationTypes.EventCancelled, new EmailContent(
                    $"Cancelled: {evt.Title}", paragraphs, new EmailAction("View your bookings", $"{Web}/bookings"),
                    [new EmailDetail(numbers.Count == 1 ? "Booking" : "Bookings", string.Join(", ", numbers))]));
            }
        });

    /// <summary>The event's time or place changed after people booked (FR-NTF-04).</summary>
    public Task EventChangedAsync(Event evt, string change, CancellationToken cancellationToken) =>
        SafelyAsync(NotificationTypes.EventChanged, evt.Id, async () =>
        {
            foreach (var (person, numbers) in await HoldersAsync(evt.Id, cancellationToken))
            {
                Queue(person, NotificationTypes.EventChanged, new EmailContent(
                    $"Change to {evt.Title}",
                    [$"The {change} of {evt.Title} has changed. Here are the details now:"],
                    new EmailAction("View your bookings", $"{Web}/bookings"),
                    [
                        new EmailDetail("When", EmailText.When(evt.StartsAtUtc, evt.EndsAtUtc, evt.TimeZoneId)),
                        new EmailDetail("Where", EmailText.Where(evt.Mode, evt.Venue, evt.Online)),
                        new EmailDetail(numbers.Count == 1 ? "Booking" : "Bookings", string.Join(", ", numbers)),
                    ],
                    "Your tickets stay valid. If you can no longer come, you can cancel from your booking, as the event's policy allows."));
            }
        });

    // ---- Moderation (to the organizer) ----------------------------------------------------------------

    /// <summary>An administrator hid, suspended, restored or removed the organizer's event (FR-ADM-03).</summary>
    public Task EventModeratedAsync(Event evt, ModerationAction action, string reason, CancellationToken cancellationToken) =>
        SafelyAsync(NotificationTypes.EventModerated, evt.Id, async () =>
        {
            var organizer = await _db.Users.AsNoTracking().Where(u => u.Id == evt.OrganizerUserId)
                .Select(u => new Person(u.Id, u.Name, u.Email!)).SingleAsync(cancellationToken);
            var (subject, what) = action switch
            {
                ModerationAction.Hide => ($"Hidden from search: {evt.Title}",
                    $"An administrator has hidden {evt.Title} from search and listings. People with the link can still see and book it."),
                ModerationAction.Suspend => ($"Suspended: {evt.Title}",
                    $"An administrator has suspended {evt.Title}. It is off the public site and cannot be booked until the suspension is lifted. Tickets already issued stay valid."),
                ModerationAction.Restore => ($"Back to normal: {evt.Title}",
                    $"An administrator has lifted the hold on {evt.Title}. It is shown again as you left it."),
                ModerationAction.Remove => ($"Cancelled by an administrator: {evt.Title}",
                    $"An administrator has cancelled {evt.Title}. Everyone holding a booking has been told, and paid bookings are refunded in full."),
                _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown moderation action."),
            };
            Queue(organizer, NotificationTypes.EventModerated, new EmailContent(
                subject, [what], new EmailAction("Open the event", OrganizerEventLink(evt.Id)),
                [new EmailDetail("Reason", reason)],
                "If you think this was a mistake, contact the CommonEventFlow team."));
        });

    // ---- Helpers -------------------------------------------------------------------------------------

    private string Web => _urls.WebBaseUrl.TrimEnd('/');

    private string BookingLink(Guid bookingId) => $"{Web}/bookings/{bookingId}";

    private string OrganizerEventLink(Guid eventId) => $"{Web}/organizer/events/{eventId}";

    /// <summary>
    /// Queues one email, and for someone with an account a matching inbox entry (FR-NTF-08): the
    /// subject, the email's first sentence, and the email's button as a link within the app. People
    /// named on a booking without an account of their own get the email only.
    /// </summary>
    private void Queue(Person to, string type, EmailContent content, bool hasAccount = true)
    {
        var inbox = hasAccount
            ? new InAppMessage(content.Subject, content.Paragraphs.Count > 0 ? content.Paragraphs[0] : content.Subject, AppPath(content.Action?.Url))
            : null;
        _outbox.Add(new NotificationRequest(hasAccount ? to.Id : null, type, EmailLayout.Render(to.Email, to.Name, content), inbox));
    }

    /// <summary>"https://events.example.com/bookings/…" → "/bookings/…"; null for anything outside the app.</summary>
    private string? AppPath(string? url) =>
        url is not null && url.StartsWith(Web + "/", StringComparison.OrdinalIgnoreCase) ? url[Web.Length..] : null;

    private EmailImage Qr(IssuedTicket ticket)
    {
        var png = TicketQr.Png(TicketQr.Payload(_tokens.TokenFor(ticket.Id, ticket.TokenVersion)), pixelsPerModule: 6);
        return new EmailImage(
            new EmailInlineImage($"{ticket.PublicCode.ToLowerInvariant()}@commoneventflow", $"{ticket.PublicCode}.png", png),
            $"QR code for ticket {ticket.PublicCode}",
            ticket.PublicCode);
    }

    private static IEnumerable<EmailDetail> EventDetails(Event evt, Booking booking) =>
    [
        new("Booking", booking.PublicBookingNumber),
        new("When", EmailText.When(evt.StartsAtUtc, evt.EndsAtUtc, evt.TimeZoneId)),
        new("Where", EmailText.Where(evt.Mode, evt.Venue, evt.Online)),
        new("Places", PlacesSummary(booking)),
    ];

    /// <summary>"2 × General, 1 × Workshop".</summary>
    private static string PlacesSummary(Booking booking) =>
        booking.Items.Count == 0
            ? EmailText.Places(booking.Places)
            : string.Join(", ", booking.Items.OrderBy(i => i.SortOrder).Select(i => $"{i.Quantity} × {i.DescriptionSnapshot}"));

    private static bool SameEmail(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    private async Task<Context> ContextAsync(Booking booking, CancellationToken cancellationToken)
    {
        var evt = await _db.Events.AsNoTracking().SingleAsync(e => e.Id == booking.EventId, cancellationToken);
        var people = await _db.Users.AsNoTracking()
            .Where(u => u.Id == booking.UserId || u.Id == evt.OrganizerUserId)
            .Select(u => new Person(u.Id, u.Name, u.Email!))
            .ToListAsync(cancellationToken);
        return new Context(evt, people.Single(p => p.Id == booking.UserId), people.Single(p => p.Id == evt.OrganizerUserId));
    }

    private async Task<IReadOnlyList<Attendee>> AttendeesAsync(Booking booking, CancellationToken cancellationToken) =>
        booking.Attendees.Count > 0
            ? booking.Attendees
            : await _db.Attendees.AsNoTracking().Where(a => a.BookingId == booking.Id).OrderBy(a => a.Position).ToListAsync(cancellationToken);

    private async Task<string> OrganizerNameAsync(Event evt, CancellationToken cancellationToken) =>
        await _db.OrganizerProfiles.AsNoTracking().Where(p => p.UserId == evt.OrganizerUserId).Select(p => p.DisplayName)
            .FirstOrDefaultAsync(cancellationToken) ?? "The organizer";

    /// <summary>The people holding bookings for the event, each with their booking numbers (one email each).</summary>
    private async Task<List<(Person Person, List<string> Numbers)>> HoldersAsync(Guid eventId, CancellationToken cancellationToken)
    {
        var rows = await (from b in _db.Bookings.AsNoTracking()
                          join u in _db.Users on b.UserId equals u.Id
                          where b.EventId == eventId && Holding.Contains(b.Status)
                          orderby b.CreatedAtUtc
                          select new { u.Id, u.Name, Email = u.Email!, b.PublicBookingNumber })
            .ToListAsync(cancellationToken);
        return rows.GroupBy(r => r.Id)
            .Select(g => (new Person(g.Key, g.First().Name, g.First().Email), g.Select(r => r.PublicBookingNumber).ToList()))
            .ToList();
    }

    private async Task SafelyAsync(string type, Guid subjectId, Func<Task> compose)
    {
        try
        {
            await compose();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // An email must never undo the booking or payment it describes.
            _logger.LogError(ex, "Could not compose the {Type} email(s) for {SubjectId}; the change itself goes ahead", type, subjectId);
        }
    }
}
