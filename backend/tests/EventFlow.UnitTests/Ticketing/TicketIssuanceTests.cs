using EventFlow.Application.Bookings;
using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Inventory;
using EventFlow.Application.Organizers;
using EventFlow.Application.Payments;
using EventFlow.Application.Ticketing;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Organizers;
using EventFlow.Domain.Ticketing;
using EventFlow.Infrastructure.Bookings;
using EventFlow.Infrastructure.Email;
using EventFlow.Infrastructure.Inventory;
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

namespace EventFlow.UnitTests.Ticketing;

/// <summary>One ticket per attendee, issued with the confirmation and voided with a cancellation (Phase 7.1).</summary>
public sealed class TicketIssuanceTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly IdentityTestHost _host = new();
    private SimulatedPaymentProvider _gateway = null!;
    private Guid _organizer;
    private Guid _attendee;
    private Guid _stranger;
    private Guid _eventId;
    private int _keys;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private AppDbContext Db => _host.Get<AppDbContext>();

    private sealed record Services(
        BookingService Bookings, PaymentService Payments, PaymentCallbackHandler Callbacks, BookingCancellationService Cancellations, TicketService Tickets);

    private Services Build()
    {
        var store = new FakeInventoryCounterStore(Db);
        var inventory = new InventoryReservationService(Db, store, _host.Clock, NullLogger<InventoryReservationService>.Instance);
        var registry = new PaymentProviderRegistry([_gateway], Options.Create(new PaymentOptions { EnabledProviders = ["simulated"] }), new TestHostEnvironment());
        var refunds = new RefundService(Db, registry, _host.Clock, TestNotifications.For(_host), NullLogger<RefundService>.Instance);
        var processor = new PaymentProcessor(Db, inventory, store, refunds, _host.Clock, TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<PaymentProcessor>.Instance);
        var bookings = new BookingService(Db, _host.Get<IBookingPricingService>(), inventory, store, _host.Clock,
            TestPlatformSettings.Defaults, TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<BookingService>.Instance);
        var urls = Options.Create(new AppUrlOptions { WebBaseUrl = "https://events.example.test" });
        return new Services(
            bookings,
            new PaymentService(Db, registry, processor, TestPlatformSettings.Defaults, _host.Clock, urls, NullLogger<PaymentService>.Instance),
            new PaymentCallbackHandler(Db, registry, processor, _host.Clock, urls, NullLogger<PaymentCallbackHandler>.Instance),
            new BookingCancellationService(Db, bookings, inventory, store, refunds, _host.Get<IEventAccessGuard>(), _host.Get<IAuditTrail>(),
                _host.Clock, TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<BookingCancellationService>.Instance),
            new TicketService(Db, TestTickets.Issuer(Db), TestTickets.Tokens(), store, _host.Clock, NullLogger<TicketService>.Instance));
    }

    private async Task SetUpAsync()
    {
        _gateway = new SimulatedPaymentProvider(_host.Get<IDistributedCache>(),
            Options.Create(new AppUrlOptions { WebBaseUrl = "https://events.example.test" }), Options.Create(new PaymentOptions()));
        await _host.SeedAsync();
        _organizer = (await _host.RegisterAsync("organizer@example.com")).Id;
        await _host.Get<IOrganizerProfileService>().CreateAsync(_organizer, new OrganizerProfileDetails("KTM Tech Circle", null, null, null, null, null, null), None);
        _attendee = (await _host.RegisterAsync("asha@example.com")).Id;
        _stranger = (await _host.RegisterAsync("bikash@example.com")).Id;
        var e = await _host.Get<IOrganizerEventService>().CreateDraftAsync(_organizer,
            EventDraftTests.Valid(categoryId: Technology) with { Venue = EventLocationTests.Venue() }, None);
        await _host.Get<IEventPolicyService>().UpdateAsync(_organizer, e.Id, 1,
            new PolicyDetails(true, 24, 0, true, ReleaseInventoryOnCancellation: true, null), None);
        _eventId = e.Id;
    }

    private async Task<Guid> TicketAsync(string name, decimal price) =>
        (await _host.Get<ITicketTypeService>().CreateAsync(_organizer, _eventId, TicketTypeTests.Details(name, price: price, quantity: 20), None)).Id;

    private async Task PublishAsync() => await _host.Get<IOrganizerEventService>().PublishAsync(_organizer, _eventId, None);

    private async Task<BookingView> BookAsync(Services s, params SelectedLine[] lines) =>
        (await s.Bookings.CreateAsync(_attendee, new CreateBookingCommand(_eventId, $"checkout-tix-{++_keys:0000}", lines, null), None)).Booking;

    private async Task<List<IssuedTicket>> TicketsAsync(Guid bookingId) =>
        await Db.IssuedTickets.AsNoTracking().Where(t => t.BookingId == bookingId).ToListAsync();

    private static async Task<DomainException> RefusedAsync(Func<Task> act) => (await act.Should().ThrowAsync<DomainException>()).Which;

    // ---- Issuing ------------------------------------------------------------------------------------

    [Fact]
    public async Task A_free_booking_gets_one_ticket_per_place_with_its_confirmation()
    {
        await SetUpAsync();
        var general = await TicketAsync("General", 0m);
        var workshop = await TicketAsync("Workshop", 0m);
        await PublishAsync();
        var s = Build();

        var booking = await BookAsync(s, new SelectedLine(general, null, 2), new SelectedLine(workshop, null, 1));

        var tickets = await TicketsAsync(booking.Id);
        tickets.Should().HaveCount(3);
        tickets.Select(t => t.AttendeeId).Should().BeEquivalentTo(booking.Attendees.Select(a => a.Id));
        tickets.Should().OnlyContain(t => t.Status == IssuedTicketStatus.Valid && t.EventId == _eventId && t.TokenVersion == 1);
        tickets.Select(t => t.PublicCode).Should().OnlyHaveUniqueItems().And.AllSatisfy(c => c.Should().MatchRegex("^TK-[2-9A-HJKMNP-TV-Z]{5}-[2-9A-HJKMNP-TV-Z]{5}$"));
        tickets.Count(t => t.TicketTypeId == workshop).Should().Be(1);

        var views = await s.Tickets.ListForBookingAsync(_attendee, booking.Id, None);
        views.Select(v => v.Admission).Should().Equal("General", "General", "Workshop");
        views.Select(v => v.AttendeeName).Should().AllBe("Asha Rai");
    }

    [Fact]
    public async Task A_paid_booking_has_no_tickets_until_payment_confirms_it_and_repeats_add_none()
    {
        await SetUpAsync();
        var general = await TicketAsync("General", 500m);
        await PublishAsync();
        var s = Build();
        var booking = await BookAsync(s, new SelectedLine(general, null, 2));
        (await s.Tickets.ListForBookingAsync(_attendee, booking.Id, None)).Should().BeEmpty("nothing is issued before payment");

        var payment = await s.Payments.StartAsync(_attendee, booking.Id, "simulated", "pay-tix-1", None);
        await _gateway.CompleteAsync(payment.Reference, SimulatedChoice.Pay, null, None);
        var callback = (await _gateway.CallbackForAsync(payment.Reference, None))!;
        await s.Callbacks.HandleAsync("simulated", callback, None);
        await s.Payments.VerifyMineAsync(_attendee, payment.Id, None);
        await s.Callbacks.HandleAsync("simulated", callback, None);

        (await TicketsAsync(booking.Id)).Should().HaveCount(2, "confirming again (callback, verify, replay) issues nothing more");
    }

    [Fact]
    public async Task Cancelling_voids_the_tickets_and_cancelling_before_payment_has_none_to_void()
    {
        await SetUpAsync();
        var free = await TicketAsync("General", 0m);
        var paid = await TicketAsync("VIP", 500m);
        await PublishAsync();
        var s = Build();
        var booked = await BookAsync(s, new SelectedLine(free, null, 2));
        var unpaid = await BookAsync(s, new SelectedLine(paid, null, 1));

        await s.Cancellations.CancelMineAsync(_attendee, booked.Id, "Plans changed.", None);
        await s.Cancellations.CancelMineAsync(_attendee, unpaid.Id, null, None);

        (await TicketsAsync(booked.Id)).Should().HaveCount(2).And.OnlyContain(t =>
            t.Status == IssuedTicketStatus.Void && t.VoidedAtUtc != null && t.VoidReason == "Booking cancelled (Plans changed.).");
        (await TicketsAsync(unpaid.Id)).Should().BeEmpty();
        (await s.Tickets.ListForBookingAsync(_attendee, booked.Id, None)).Should().OnlyContain(v => v.Status == IssuedTicketStatus.Void);
    }

    [Fact]
    public async Task Tickets_missing_from_a_confirmed_booking_are_issued_when_it_is_read()
    {
        await SetUpAsync();
        var general = await TicketAsync("General", 0m);
        await PublishAsync();
        var s = Build();
        var booking = await BookAsync(s, new SelectedLine(general, null, 2));
        // As for bookings confirmed before ticketing existed.
        Db.IssuedTickets.RemoveRange(Db.IssuedTickets);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();

        (await s.Tickets.ListForBookingAsync(_attendee, booking.Id, None)).Should().HaveCount(2);
        (await s.Tickets.ListForBookingAsync(_attendee, booking.Id, None)).Should().HaveCount(2);
        (await TicketsAsync(booking.Id)).Should().HaveCount(2);
    }

    [Fact]
    public async Task Another_persons_tickets_are_not_found()
    {
        await SetUpAsync();
        var general = await TicketAsync("General", 0m);
        await PublishAsync();
        var s = Build();
        var booking = await BookAsync(s, new SelectedLine(general, null, 1));

        (await RefusedAsync(() => s.Tickets.ListForBookingAsync(_stranger, booking.Id, None))).Code.Should().Be(ErrorCodes.NotFound);
    }

    // ---- Showing a ticket (Phase 7.2) ---------------------------------------------------------------

    [Fact]
    public async Task The_booker_sees_a_ticket_with_its_event_and_a_QR_code_that_scans_to_its_token()
    {
        await SetUpAsync();
        var general = await TicketAsync("General", 0m);
        await PublishAsync();
        var s = Build();
        var booking = await BookAsync(s, new SelectedLine(general, null, 2));
        var ticket = (await TicketsAsync(booking.Id)).OrderBy(t => t.PublicCode).First();

        var detail = await s.Tickets.GetMineAsync(_attendee, ticket.PublicCode.ToLowerInvariant().Replace('-', ' '), None);

        detail.Ticket.Code.Should().Be(ticket.PublicCode);
        detail.BookingNumber.Should().Be(booking.BookingNumber);
        detail.Event.Should().Match<TicketEventView>(e => e.Id == _eventId && e.VenueName != null && e.TimeZoneId == "Asia/Kathmandu");
        var scanned = QrReader.Read(detail.QrCodePng!).Text;
        scanned.Should().Be($"EFT1.{TestTickets.Tokens().TokenFor(ticket.Id, 1)}");
        TicketTokens.Hash(scanned[5..]).Should().Equal(ticket.TokenHash, "a scan finds the ticket by its stored hash");
        scanned.Should().NotContain("Asha").And.NotContain(ticket.Id.ToString("N")).And.NotContain(ticket.PublicCode);
    }

    [Fact]
    public async Task A_void_ticket_has_no_QR_code_and_other_peoples_tickets_are_not_found()
    {
        await SetUpAsync();
        var general = await TicketAsync("General", 0m);
        await PublishAsync();
        var s = Build();
        var booking = await BookAsync(s, new SelectedLine(general, null, 1));
        var code = (await TicketsAsync(booking.Id)).Single().PublicCode;

        (await RefusedAsync(() => s.Tickets.GetMineAsync(_stranger, code, None))).Code.Should().Be(ErrorCodes.NotFound);
        (await RefusedAsync(() => s.Tickets.GetMineAsync(_attendee, "TK-22222-22222", None))).Code.Should().Be(ErrorCodes.NotFound);
        (await RefusedAsync(() => s.Tickets.GetMineAsync(_attendee, "'; drop table", None))).Code.Should().Be(ErrorCodes.NotFound);

        await s.Cancellations.CancelMineAsync(_attendee, booking.Id, null, None);
        var voided = await s.Tickets.GetMineAsync(_attendee, code, None);
        voided.Ticket.Status.Should().Be(IssuedTicketStatus.Void);
        voided.QrCodePng.Should().BeNull();
    }

    [Fact]
    public async Task My_tickets_list_upcoming_valid_tickets_first_then_the_rest()
    {
        await SetUpAsync();
        var general = await TicketAsync("General", 0m);
        await PublishAsync();
        var s = Build();
        var kept = await BookAsync(s, new SelectedLine(general, null, 2));
        var dropped = await BookAsync(s, new SelectedLine(general, null, 1));
        await s.Cancellations.CancelMineAsync(_attendee, dropped.Id, null, None);

        var page = await s.Tickets.ListMineAsync(_attendee, new PageRequest(1, 10), None);

        page.TotalCount.Should().Be(3);
        page.Items.Select(t => (t.BookingId, t.Upcoming, t.Ticket.Status)).Should().Equal(
            (kept.Id, true, IssuedTicketStatus.Valid), (kept.Id, true, IssuedTicketStatus.Valid), (dropped.Id, false, IssuedTicketStatus.Void));
        page.Items[0].Should().Match<MyTicketView>(t => t.EventTitle != "" && t.City != null && t.TimeZoneId == "Asia/Kathmandu");
        (await s.Tickets.ListMineAsync(_stranger, new PageRequest(1, 10), None)).TotalCount.Should().Be(0);

        _host.Clock.Now = new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero); // long after the event
        (await s.Tickets.ListMineAsync(_attendee, new PageRequest(1, 10), None)).Items.Should().OnlyContain(t => !t.Upcoming);
    }

    // ---- Tokens and codes ---------------------------------------------------------------------------

    [Fact]
    public void A_token_is_derived_from_the_ticket_and_its_version_and_only_its_hash_is_stored()
    {
        var tokens = TestTickets.Tokens();
        var id = Guid.Parse("4f0c1e2d-5b6a-4c7d-8e9f-0a1b2c3d4e5f");

        var token = tokens.TokenFor(id, 1);

        token.Should().MatchRegex("^[A-Za-z0-9_-]{43}$", "256 bits, Base64url, safe in a QR code or a URL");
        tokens.TokenFor(id, 1).Should().Be(token, "the same ticket shows the same QR code every time");
        tokens.TokenFor(id, 2).Should().NotBe(token, "a new version replaces a leaked QR code");
        tokens.TokenFor(Guid.NewGuid(), 1).Should().NotBe(token);
        new TicketTokens(Options.Create(new TicketOptions { TokenKey = Convert.ToBase64String(new byte[32]) })).TokenFor(id, 1)
            .Should().NotBe(token, "without the server's key, nobody can make a valid token");
        tokens.HashFor(id, 1).Should().Equal(TicketTokens.Hash(token)).And.HaveCount(32);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("CHANGE_ME_base64_random_32_bytes_or_more", false)]
    [InlineData("not base64!", false)]
    [InlineData("c2hvcnQta2V5", false)] // 9 bytes
    [InlineData(TestTickets.Key, true)]
    public void The_token_key_must_be_a_real_secret(string? key, bool valid) =>
        new TicketOptionsValidator().Validate(null, new TicketOptions { TokenKey = key! }).Succeeded.Should().Be(valid);

    [Theory]
    [InlineData("TK-7K3M9-QX2AB", "TK-7K3M9-QX2AB")]
    [InlineData("tk 7k3m9 qx2ab", "TK-7K3M9-QX2AB")]
    [InlineData("7K3M9QX2AB", "TK-7K3M9-QX2AB")]
    [InlineData("TK-7K3M9-QX2A", null)]
    [InlineData("TK-7K3M9-QX2A1", null)] // 1 is not in the alphabet
    [InlineData("", null)]
    public void Codes_typed_by_hand_are_normalized(string input, string? expected) =>
        IssuedTicket.NormalizeCode(input).Should().Be(expected);

    [Fact]
    public async Task Tickets_are_only_for_confirmed_bookings_and_voiding_twice_changes_nothing()
    {
        await SetUpAsync();
        var general = await TicketAsync("General", 500m);
        await PublishAsync();
        var s = Build();
        var view = await BookAsync(s, new SelectedLine(general, null, 1));
        var booking = await Db.Bookings.Include(b => b.Attendees).Include(b => b.Items).AsNoTracking().SingleAsync(b => b.Id == view.Id);

        var issue = () => IssuedTicket.IssueFor(booking, booking.Attendees, booking.Items, new HashSet<Guid>(), _ => new byte[32], DateTimeOffset.UtcNow);
        issue.Should().Throw<DomainException>().Which.Code.Should().Be(ErrorCodes.InvalidStatusTransition);

        booking.Confirm(DateTimeOffset.UtcNow, BookingActor.System);
        var ticket = IssuedTicket.IssueFor(booking, booking.Attendees, booking.Items, new HashSet<Guid>(), _ => new byte[32], DateTimeOffset.UtcNow).Single();
        IssuedTicket.IssueFor(booking, booking.Attendees, booking.Items, new HashSet<Guid> { ticket.AttendeeId }, _ => new byte[32], DateTimeOffset.UtcNow)
            .Should().BeEmpty();
        ticket.Void("Cancelled.", DateTimeOffset.UtcNow).Should().BeTrue();
        ticket.Void("Again.", DateTimeOffset.UtcNow).Should().BeFalse();
        ticket.VoidReason.Should().Be("Cancelled.");
    }
}
