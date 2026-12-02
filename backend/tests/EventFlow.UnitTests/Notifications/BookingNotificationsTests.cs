using EventFlow.Application.Bookings;
using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Common.Email;
using EventFlow.Application.Inventory;
using EventFlow.Application.Organizers;
using EventFlow.Application.Payments;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Organizers;
using EventFlow.Infrastructure.Bookings;
using EventFlow.Infrastructure.Email;
using EventFlow.Infrastructure.Inventory;
using EventFlow.Infrastructure.Notifications;
using EventFlow.Infrastructure.Payments;
using EventFlow.Infrastructure.Persistence;
using EventFlow.Infrastructure.Ticketing;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.Inventory;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EventFlow.UnitTests.Notifications;

/// <summary>The booking, payment and event emails (Phase 8.2).</summary>
public sealed class BookingNotificationsTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly CancellationToken None = CancellationToken.None;
    private const string When = "Saturday 20 March 2027, 18:00 to 21:00 (Asia/Kathmandu, UTC+05:45)";

    private readonly IdentityTestHost _host = new();
    private SimulatedPaymentProvider _gateway = null!;
    private Guid _organizer;
    private Guid _attendee;
    private Guid _eventId;
    private int _keys;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private AppDbContext Db => _host.Get<AppDbContext>();

    private TestEmailSender Mail => _host.Email;

    private sealed record Services(BookingService Bookings, PaymentService Payments, BookingCancellationService Cancellations, RefundManagementService Refunds);

    private Services Build()
    {
        var store = new FakeInventoryCounterStore(Db);
        var inventory = new InventoryReservationService(Db, store, _host.Clock, NullLogger<InventoryReservationService>.Instance);
        var registry = new PaymentProviderRegistry([_gateway], Options.Create(new PaymentOptions { EnabledProviders = ["simulated"] }), new TestHostEnvironment());
        var refunds = new RefundService(Db, registry, _host.Clock, TestNotifications.For(_host), NullLogger<RefundService>.Instance);
        var processor = new PaymentProcessor(Db, inventory, store, refunds, _host.Clock, TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<PaymentProcessor>.Instance);
        var bookings = new BookingService(Db, _host.Get<IBookingPricingService>(), inventory, store, _host.Clock,
            TestPlatformSettings.Defaults, TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<BookingService>.Instance);
        return new Services(
            bookings,
            new PaymentService(Db, registry, processor, TestPlatformSettings.Defaults, _host.Clock, Options.Create(new AppUrlOptions { WebBaseUrl = TestNotifications.Web }), NullLogger<PaymentService>.Instance),
            new BookingCancellationService(Db, bookings, inventory, store, refunds, _host.Get<IEventAccessGuard>(), _host.Get<IAuditTrail>(),
                _host.Clock, TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<BookingCancellationService>.Instance),
            new RefundManagementService(Db, refunds, _host.Get<IEventAccessGuard>(), _host.Get<IAuditTrail>(), _host.Clock, NullLogger<RefundManagementService>.Instance));
    }

    private async Task<Guid> SetUpAsync(decimal price = 0m, AttendeeDetailsMode? form = null, int refundPercent = 0, string title = "Kathmandu Design Sprint")
    {
        _gateway = new SimulatedPaymentProvider(_host.Get<IDistributedCache>(),
            Options.Create(new AppUrlOptions { WebBaseUrl = TestNotifications.Web }), Options.Create(new PaymentOptions()));
        await _host.SeedAsync();
        _organizer = (await _host.RegisterAsync("organizer@example.com", name: "Kiran Shrestha")).Id;
        await _host.Get<IOrganizerProfileService>().CreateAsync(_organizer, new OrganizerProfileDetails("KTM Tech Circle", null, null, null, null, null, null), None);
        _attendee = (await _host.RegisterAsync("asha@example.com", name: "Asha Rai")).Id;
        var e = await _host.Get<IOrganizerEventService>().CreateDraftAsync(_organizer,
            EventDraftTests.Valid(title: title, categoryId: Technology, starts: new DateTime(2027, 3, 20, 18, 0, 0), ends: new DateTime(2027, 3, 20, 21, 0, 0))
                with
            { Venue = EventLocationTests.Venue() }, None);
        var ticket = await _host.Get<ITicketTypeService>().CreateAsync(_organizer, e.Id, TicketTypeTests.Details("General", price: price, quantity: 20), None);
        await _host.Get<IEventPolicyService>().UpdateAsync(_organizer, e.Id, 1, new PolicyDetails(true, 24, refundPercent, true, true, null), None);
        if (form is { } mode)
        {
            await _host.Get<IAttendeeFormService>().ReplaceAsync(_organizer, e.Id, new AttendeeFormDetails(mode, []), "0", None);
        }
        await _host.Get<IOrganizerEventService>().PublishAsync(_organizer, e.Id, None);
        _eventId = e.Id;
        Mail.Clear();
        return ticket.Id;
    }

    private async Task<BookingView> BookAsync(Services s, Guid ticket, int places = 2, IReadOnlyList<AttendeeSubmission>? people = null) =>
        (await s.Bookings.CreateAsync(_attendee, new CreateBookingCommand(_eventId, $"checkout-mail-{++_keys:0000}", [new SelectedLine(ticket, null, places)], people), None)).Booking;

    private async Task<(BookingView Booking, PaymentView Payment)> PaidAsync(Services s, Guid ticket, decimal? paidAmount = null, SimulatedChoice choice = SimulatedChoice.Pay)
    {
        var booking = await BookAsync(s, ticket);
        var payment = await s.Payments.StartAsync(_attendee, booking.Id, "simulated", $"pay-mail-{_keys:0000}", None);
        await _gateway.CompleteAsync(payment.Reference, choice, paidAmount, None);
        return (booking, await s.Payments.VerifyMineAsync(_attendee, payment.Id, None));
    }

    private EmailMessage To(string address) => Mail.Sent.Should().ContainSingle(m => m.ToAddress == address).Subject;

    // ---- Confirmations --------------------------------------------------------------------------

    [Fact]
    public async Task A_free_booking_sends_the_booker_a_confirmation_and_the_organizer_a_notice()
    {
        var ticket = await SetUpAsync();
        var s = Build();

        var booking = await BookAsync(s, ticket);

        Mail.Sent.Should().HaveCount(2);
        var mine = To("asha@example.com");
        mine.Subject.Should().Be("Booking confirmed: Kathmandu Design Sprint");
        mine.TextBody.Should().Contain("Hello Asha Rai,").And.Contain($"Booking: {booking.BookingNumber}")
            .And.Contain($"When: {When}").And.Contain("Places: 2 × General").And.Contain($"View your tickets: {TestNotifications.Web}/bookings/{booking.Id}")
            .And.NotContain("Total:", "it was free");
        mine.InlineImages.Should().BeNull("the booker sees the QR codes on the booking page");

        var notice = To("organizer@example.com");
        notice.Subject.Should().Be("New booking for Kathmandu Design Sprint");
        notice.TextBody.Should().Contain("Asha Rai booked 2 places.").And.Contain($"{TestNotifications.Web}/organizer/events/{_eventId}");
    }

    [Fact]
    public async Task Other_people_on_the_booking_get_their_own_tickets_with_QR_codes_that_scan()
    {
        var ticket = await SetUpAsync(form: AttendeeDetailsMode.EveryAttendee);
        var s = Build();

        var booking = await BookAsync(s, ticket, places: 3, people:
        [
            new AttendeeSubmission(0, "Asha Rai", "ASHA@example.com", null, []),
            new AttendeeSubmission(0, "Bikash Thapa", "bikash@example.com", null, []),
            new AttendeeSubmission(0, "Bikash's Friend", "bikash@example.com", null, []),
        ]);

        Mail.Sent.Select(m => m.ToAddress).Should().BeEquivalentTo(["asha@example.com", "organizer@example.com", "bikash@example.com"],
            "one email per person: the booker's own place is on their confirmation");
        var bikash = To("bikash@example.com");
        bikash.Subject.Should().Be("Your tickets for Kathmandu Design Sprint");
        bikash.TextBody.Should().Contain("Asha Rai booked 2 places for you").And.Contain($"Booking: {booking.BookingNumber}");
        bikash.InlineImages.Should().HaveCount(2);

        var tickets = await Db.IssuedTickets.AsNoTracking().Where(t => t.BookingId == booking.Id).ToListAsync();
        foreach (var image in bikash.InlineImages!)
        {
            bikash.HtmlBody.Should().Contain($"src=\"cid:{image.ContentId}\"");
            var hash = TicketTokens.Hash(QrReader.Read(image.Png).Text[5..]);
            tickets.Should().Contain(t => hash.SequenceEqual(t.TokenHash), "each QR code is a real ticket's");
            bikash.TextBody.Should().Contain(image.FileName.Replace(".png", "", StringComparison.Ordinal));
        }
        To("asha@example.com").TextBody.Should().Contain("The other people named on the booking get theirs by email.");
    }

    [Fact]
    public async Task A_paid_booking_is_confirmed_by_email_once_the_payment_is_verified()
    {
        var ticket = await SetUpAsync(price: 500m);
        var s = Build();

        var (booking, _) = await PaidAsync(s, ticket);

        var mine = To("asha@example.com");
        mine.TextBody.Should().Contain("We received your payment of NPR 1,000.00.").And.Contain("Total: NPR 1,000.00");
        To("organizer@example.com").TextBody.Should().Contain("Asha Rai booked 2 places and paid NPR 1,000.00.");
        booking.Status.Should().Be(BookingStatus.PendingPayment, "nothing is sent while the booking only waits for payment");
    }

    [Fact]
    public async Task A_declined_payment_tells_the_booker_they_can_try_again()
    {
        var ticket = await SetUpAsync(price: 500m);
        var s = Build();

        await PaidAsync(s, ticket, choice: SimulatedChoice.Fail);

        var mail = To("asha@example.com");
        mail.Subject.Should().Be("Payment not completed: Kathmandu Design Sprint");
        mail.TextBody.Should().Contain("did not go through: The simulated payment was declined.").And.Contain("Your places are held until").And.Contain("Asia/Kathmandu");
    }

    [Fact]
    public async Task A_mismatched_payment_tells_the_booker_it_is_being_checked()
    {
        var ticket = await SetUpAsync(price: 500m);
        var s = Build();

        await PaidAsync(s, ticket, paidAmount: 10m);

        To("asha@example.com").Subject.Should().Be("We are checking your payment: Kathmandu Design Sprint");
        Mail.Sent.Should().NotContain(m => m.ToAddress == "organizer@example.com", "not a booking yet");
    }

    // ---- Cancellations and refunds --------------------------------------------------------------

    [Fact]
    public async Task An_attendees_cancellation_sends_a_receipt_with_the_refund_and_tells_the_organizer()
    {
        var ticket = await SetUpAsync(price: 500m, refundPercent: 50);
        var s = Build();
        var (booking, _) = await PaidAsync(s, ticket);
        Mail.Clear();

        await s.Cancellations.CancelMineAsync(_attendee, booking.Id, null, None);

        var receipt = Mail.Sent.Single(m => m.ToAddress == "asha@example.com" && m.Subject.StartsWith("Booking cancelled", StringComparison.Ordinal));
        receipt.TextBody.Should().Contain("Your booking for Kathmandu Design Sprint is cancelled.").And.Contain("A refund of NPR 500.00 is on its way");
        Mail.Sent.Should().Contain(m => m.ToAddress == "asha@example.com" && m.Subject == "Refund completed: NPR 500.00");
        To("organizer@example.com").TextBody.Should().Contain("Asha Rai cancelled 2 places. They are being refunded NPR 500.00.");
    }

    [Fact]
    public async Task No_refund_policies_are_stated_and_organizer_cancellations_carry_their_reason()
    {
        var ticket = await SetUpAsync(price: 500m);
        var s = Build();
        var (first, _) = await PaidAsync(s, ticket);
        var (second, _) = await PaidAsync(s, ticket);
        Mail.Clear();

        await s.Cancellations.CancelMineAsync(_attendee, first.Id, null, None);
        await s.Cancellations.CancelForOrganizerAsync(_organizer, _eventId, second.Id, "The hall was double-booked.", None);

        var receipts = Mail.Sent.Where(m => m.ToAddress == "asha@example.com" && m.Subject.StartsWith("Booking cancelled", StringComparison.Ordinal)).ToList();
        receipts[0].TextBody.Should().Contain("there is no refund");
        receipts[1].TextBody.Should().Contain("The organizer cancelled your booking").And.Contain("Their reason: The hall was double-booked.")
            .And.Contain("A refund of NPR 1,000.00 is on its way");
        Mail.Sent.Count(m => m.ToAddress == "organizer@example.com").Should().Be(1, "only the attendee's own cancellation is news to the organizer");
    }

    // ---- Event-wide news ----------------------------------------------------------------------

    [Fact]
    public async Task Cancelling_the_event_tells_each_person_holding_bookings_once()
    {
        var ticket = await SetUpAsync(price: 500m);
        var s = Build();
        var (paid, _) = await PaidAsync(s, ticket);
        var unpaid = await BookAsync(s, ticket);
        var dropped = await BookAsync(s, ticket);
        await s.Cancellations.CancelMineAsync(_attendee, dropped.Id, null, None);
        var other = await _host.RegisterAsync("bikash@example.com", name: "Bikash Thapa");
        var hers = (await s.Bookings.CreateAsync(other.Id, new CreateBookingCommand(_eventId, "checkout-bikash", [new SelectedLine(ticket, null, 1)], null), None)).Booking;
        Mail.Clear();

        await _host.Get<IOrganizerEventService>().CancelAsync(_organizer, _eventId, "The speaker is ill.", None);

        Mail.Sent.Select(m => m.ToAddress).Should().BeEquivalentTo(["asha@example.com", "bikash@example.com"]);
        var asha = To("asha@example.com");
        asha.Subject.Should().Be("Cancelled: Kathmandu Design Sprint");
        asha.TextBody.Should().Contain($"KTM Tech Circle has cancelled Kathmandu Design Sprint, which was due on {When}.")
            .And.Contain("Their message: The speaker is ill.")
            .And.Contain($"Bookings: {paid.BookingNumber}, {unpaid.BookingNumber}").And.NotContain(dropped.BookingNumber);
        To("bikash@example.com").TextBody.Should().Contain($"Booking: {hers.BookingNumber}");
    }

    [Fact]
    public async Task A_new_time_or_place_is_announced_to_booked_people_but_draft_edits_are_not()
    {
        var ticket = await SetUpAsync();
        var s = Build();
        await BookAsync(s, ticket);
        Mail.Clear();
        var events = _host.Get<IOrganizerEventService>();
        var current = await events.GetAsync(_organizer, _eventId, None);

        await events.UpdateDetailsAsync(_organizer, _eventId,
            EventDraftTests.Valid(title: "Kathmandu Design Sprint", categoryId: Technology, starts: new DateTime(2027, 3, 21, 18, 0, 0), ends: new DateTime(2027, 3, 21, 21, 0, 0))
                with
            { Venue = EventLocationTests.Venue() },
            current.Version, None);

        var mail = To("asha@example.com");
        mail.Subject.Should().Be("Change to Kathmandu Design Sprint");
        mail.TextBody.Should().Contain("The time of Kathmandu Design Sprint has changed.").And.Contain("When: Sunday 21 March 2027, 18:00 to 21:00");

        Mail.Clear();
        await events.SetLocationAsync(_organizer, _eventId, EventMode.Physical,
            new VenueDetails("Hotel Yak & Yeti", "Durbar Marg", "Kathmandu", null, "NP", null, null, null), null, None);
        To("asha@example.com").TextBody.Should().Contain("The place of Kathmandu Design Sprint has changed.").And.Contain("Where: Hotel Yak & Yeti, Durbar Marg, Kathmandu");

        Mail.Clear();
        var draft = await events.CreateDraftAsync(_organizer, EventDraftTests.Valid(categoryId: Technology), None);
        await events.UpdateDetailsAsync(_organizer, draft.Id, EventDraftTests.Valid(categoryId: Technology, starts: new DateTime(2027, 4, 1, 9, 0, 0), ends: new DateTime(2027, 4, 1, 10, 0, 0)), draft.Version, None);
        Mail.Sent.Should().BeEmpty("nobody has booked a draft");
    }

    // ---- Robustness ---------------------------------------------------------------------------

    [Fact]
    public async Task A_failure_while_composing_emails_never_undoes_the_booking()
    {
        var ticket = await SetUpAsync();
        var s = Build();
        Mail.Fail = true; // the inline test outbox sends at once, so this makes composing throw

        var booking = await BookAsync(s, ticket);

        (await Db.Bookings.AsNoTracking().SingleAsync(b => b.Id == booking.Id)).Status.Should().Be(BookingStatus.Confirmed);
        (await Db.IssuedTickets.CountAsync(t => t.BookingId == booking.Id)).Should().Be(2);
    }

    [Fact]
    public async Task Titles_and_names_cannot_inject_markup()
    {
        var ticket = await SetUpAsync(title: "<a href=\"https://evil.example\">Free prizes</a>");
        var s = Build();

        await BookAsync(s, ticket);

        var html = To("asha@example.com").HtmlBody;
        html.Should().NotContain("<a href=\"https://evil.example\">").And.Contain("&lt;a href=&quot;https://evil.example&quot;&gt;");
    }

    [Theory]
    [InlineData("2027-03-20T12:15:00Z", "2027-03-20T15:15:00Z", "Asia/Kathmandu", "Saturday 20 March 2027, 18:00 to 21:00 (Asia/Kathmandu, UTC+05:45)")]
    [InlineData("2027-03-20T12:15:00Z", "2027-03-21T15:15:00Z", "Asia/Kathmandu", "Saturday 20 March 2027, 18:00 to Sunday 21 March 2027, 21:00 (Asia/Kathmandu, UTC+05:45)")]
    [InlineData("2027-07-04T22:00:00Z", "2027-07-05T01:00:00Z", "America/New_York", "Sunday 4 July 2027, 18:00 to 21:00 (America/New_York, UTC-04:00)")]
    public void Times_are_written_in_the_events_own_zone(string start, string end, string zone, string expected) =>
        EmailText.When(DateTimeOffset.Parse(start, System.Globalization.CultureInfo.InvariantCulture),
            DateTimeOffset.Parse(end, System.Globalization.CultureInfo.InvariantCulture), zone).Should().Be(expected);
}
