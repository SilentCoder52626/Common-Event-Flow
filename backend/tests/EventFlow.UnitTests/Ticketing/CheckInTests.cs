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
using EventFlow.Domain.Payments;
using EventFlow.Domain.Ticketing;
using EventFlow.Infrastructure.Bookings;
using EventFlow.Infrastructure.Inventory;
using EventFlow.Infrastructure.Payments;
using EventFlow.Infrastructure.Persistence;
using EventFlow.Infrastructure.Ticketing;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.Inventory;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EventFlow.UnitTests.Ticketing;

/// <summary>Checking ticket holders in at the door (Phase 7.3).</summary>
public sealed class CheckInTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly CancellationToken None = CancellationToken.None;

    /// <summary>The events run 18:00-21:00 Kathmandu on 20 March 2027 (12:15-15:15 UTC).</summary>
    private static readonly DateTimeOffset Start = new(2027, 3, 20, 12, 15, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = new(2027, 3, 20, 15, 15, 0, TimeSpan.Zero);

    private readonly IdentityTestHost _host = new();
    private Guid _organizer;
    private Guid _attendee;
    private Guid _stranger;
    private int _keys;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private AppDbContext Db => _host.Get<AppDbContext>();

    private FakeInventoryCounterStore Store => new(Db);

    private CheckInService CheckIns() =>
        new(Db, _host.Get<IEventAccessGuard>(), Store, _host.Get<IAuditTrail>(), _host.Clock, NullLogger<CheckInService>.Instance);

    private BookingService Bookings()
    {
        var store = Store;
        return new BookingService(Db, _host.Get<IBookingPricingService>(),
            new InventoryReservationService(Db, store, _host.Clock, NullLogger<InventoryReservationService>.Instance), store, _host.Clock,
            Options.Create(new BookingOptions()), TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<BookingService>.Instance);
    }

    private BookingCancellationService Cancellations()
    {
        var store = Store;
        var registry = new PaymentProviderRegistry([], Options.Create(new PaymentOptions()), new TestHostEnvironment());
        return new BookingCancellationService(Db, Bookings(),
            new InventoryReservationService(Db, store, _host.Clock, NullLogger<InventoryReservationService>.Instance), store,
            new RefundService(Db, registry, _host.Clock, TestNotifications.For(_host), NullLogger<RefundService>.Instance), _host.Get<IEventAccessGuard>(),
            _host.Get<IAuditTrail>(), _host.Clock, TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<BookingCancellationService>.Instance);
    }

    private async Task PeopleAsync()
    {
        await _host.SeedAsync();
        _organizer = (await _host.RegisterAsync("organizer@example.com")).Id;
        await _host.Get<IOrganizerProfileService>().CreateAsync(_organizer, new OrganizerProfileDetails("KTM Tech Circle", null, null, null, null, null, null), None);
        _attendee = (await _host.RegisterAsync("asha@example.com")).Id;
        _stranger = (await _host.RegisterAsync("bikash@example.com")).Id;
    }

    /// <summary>A published free event with one ticket type, and a booking of <paramref name="places"/> on it: its tickets' ids.</summary>
    private async Task<(Guid Event, Guid Booking, List<IssuedTicket> Tickets)> BookedEventAsync(int places = 2, string title = "Door Night")
    {
        var e = await _host.Get<IOrganizerEventService>().CreateDraftAsync(_organizer,
            EventDraftTests.Valid(title: title, categoryId: Technology, starts: new DateTime(2027, 3, 20, 18, 0, 0), ends: new DateTime(2027, 3, 20, 21, 0, 0))
                with
            { Venue = EventLocationTests.Venue() }, None);
        var ticketType = await _host.Get<ITicketTypeService>().CreateAsync(_organizer, e.Id, TicketTypeTests.Details("General", price: 0m, quantity: 20), None);
        await _host.Get<IOrganizerEventService>().PublishAsync(_organizer, e.Id, None);
        var booking = (await Bookings().CreateAsync(_attendee,
            new CreateBookingCommand(e.Id, $"checkout-door-{++_keys:0000}", [new SelectedLine(ticketType.Id, null, places)], null), None)).Booking;
        var tickets = await Db.IssuedTickets.AsNoTracking().Where(t => t.BookingId == booking.Id).OrderBy(t => t.PublicCode).ToListAsync();
        return (e.Id, booking.Id, tickets);
    }

    private static CheckInInput Qr(IssuedTicket t) => new($"EFT1.{TestTickets.Tokens().TokenFor(t.Id, t.TokenVersion)}", null);

    private static CheckInInput Typed(string code) => new(null, code);

    private void AtTheDoor() => _host.Clock.Now = Start.AddMinutes(-30);

    private static async Task<DomainException> RefusedAsync(Func<Task> act) => (await act.Should().ThrowAsync<DomainException>()).Which;

    // ---- Admitting ---------------------------------------------------------------------------------

    [Fact]
    public async Task A_scanned_ticket_is_admitted_once_with_the_time_operator_and_method()
    {
        await PeopleAsync();
        var (eventId, _, tickets) = await BookedEventAsync();
        AtTheDoor();
        var service = CheckIns();

        var looked = await service.ValidateAsync(_organizer, eventId, Qr(tickets[0]), None);
        var admitted = await service.CheckInAsync(_organizer, eventId, Qr(tickets[0]), None);
        _host.Clock.Now = _host.Clock.Now.AddMinutes(1);
        var again = await service.CheckInAsync(_organizer, eventId, Qr(tickets[0]), None);

        looked.Should().Match<CheckInResult>(r => r.Outcome == CheckInOutcome.Admit && r.Message == "Valid ticket: ready to check in." && r.CheckIn == null);
        admitted.Should().Match<CheckInResult>(r => r.Admitted && r.Outcome == CheckInOutcome.Admit && r.Message == "Checked in.");
        admitted.Ticket.Should().Match<CheckInTicketView>(t => t.Code == tickets[0].PublicCode && t.AttendeeName == "Asha Rai" && t.Admission == "General");
        var operatorName = await Db.Users.Where(u => u.Id == _organizer).Select(u => u.Name).SingleAsync();
        admitted.CheckIn.Should().Match<CheckInView>(c =>
            c.Method == CheckInMethod.QrScan && c.Status == CheckInStatus.Active && c.CheckedInBy == operatorName && c.CheckedInAtUtc == Start.AddMinutes(-30));

        again.Should().Match<CheckInResult>(r => !r.Admitted && r.Outcome == CheckInOutcome.AlreadyCheckedIn && r.Message == "Already checked in.");
        again.CheckIn!.Id.Should().Be(admitted.CheckIn!.Id, "the door is shown the earlier check-in");
        (await Db.CheckIns.CountAsync()).Should().Be(1);
        (await service.CheckInAsync(_organizer, eventId, Qr(tickets[1]), None)).Admitted.Should().BeTrue("each ticket is its own admission");
    }

    [Fact]
    public async Task A_typed_code_is_a_manual_check_in_and_is_audited()
    {
        await PeopleAsync();
        var (eventId, _, tickets) = await BookedEventAsync();
        AtTheDoor();

        var result = await CheckIns().CheckInAsync(_organizer, eventId, Typed(tickets[0].PublicCode.ToLowerInvariant().Replace('-', ' ')), None);

        result.CheckIn!.Method.Should().Be(CheckInMethod.Manual);
        (await Db.AuditLog.AsNoTracking().Where(a => a.EntityId == tickets[0].Id).Select(a => a.Action).ToListAsync())
            .Should().Equal(AuditActions.TicketCheckedInManually);
    }

    // ---- Refusing ----------------------------------------------------------------------------------

    [Fact]
    public async Task Unknown_codes_and_other_events_tickets_are_refused_without_revealing_anything()
    {
        await PeopleAsync();
        var (door, _, _) = await BookedEventAsync(title: "Door Night");
        var (_, _, elsewhere) = await BookedEventAsync(title: "Another Night");
        AtTheDoor();
        var service = CheckIns();

        foreach (var input in new[] { new CheckInInput("https://example.com/", null), new CheckInInput($"EFT1.{new string('A', 43)}", null), Typed("TK-22222-22222"), Typed("nonsense") })
        {
            (await service.CheckInAsync(_organizer, door, input, None)).Should().Match<CheckInResult>(r =>
                r.Outcome == CheckInOutcome.NotFound && r.Ticket == null && r.Message == "No ticket matches this code.");
        }
        var wrong = await service.CheckInAsync(_organizer, door, Qr(elsewhere[0]), None);
        wrong.Should().Match<CheckInResult>(r => r.Outcome == CheckInOutcome.WrongEvent && r.Ticket == null && r.CheckIn == null);
        (await Db.CheckIns.AnyAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task Cancelled_tickets_are_refused()
    {
        await PeopleAsync();
        var (eventId, bookingId, tickets) = await BookedEventAsync();
        await Cancellations().CancelMineAsync(_attendee, bookingId, null, None);
        AtTheDoor();

        var result = await CheckIns().CheckInAsync(_organizer, eventId, Qr(tickets[0]), None);

        result.Should().Match<CheckInResult>(r => r.Outcome == CheckInOutcome.TicketVoid && r.Message == "This ticket was cancelled.");
        result.Ticket!.Code.Should().Be(tickets[0].PublicCode, "the door may see whose ticket it is");
    }

    [Fact]
    public async Task Check_in_opens_a_day_before_and_closes_twelve_hours_after_the_event()
    {
        await PeopleAsync();
        var (eventId, _, tickets) = await BookedEventAsync();
        var service = CheckIns();

        _host.Clock.Now = Start - CheckInRules.OpensBeforeStart - TimeSpan.FromMinutes(1);
        (await service.CheckInAsync(_organizer, eventId, Qr(tickets[0]), None)).Outcome.Should().Be(CheckInOutcome.TooEarly);
        _host.Clock.Now = End + CheckInRules.ClosesAfterEnd + TimeSpan.FromMinutes(1);
        (await service.CheckInAsync(_organizer, eventId, Qr(tickets[0]), None)).Outcome.Should().Be(CheckInOutcome.EventOver);
        _host.Clock.Now = End + TimeSpan.FromHours(2);
        (await service.CheckInAsync(_organizer, eventId, Qr(tickets[0]), None)).Outcome.Should().Be(CheckInOutcome.Admit, "late arrivals still get in");
    }

    [Fact]
    public async Task A_cancelled_event_admits_no_one()
    {
        await PeopleAsync();
        var (eventId, _, tickets) = await BookedEventAsync();
        await _host.Get<IOrganizerEventService>().CancelAsync(_organizer, eventId, "The venue flooded overnight.", None);
        AtTheDoor();

        (await CheckIns().CheckInAsync(_organizer, eventId, Qr(tickets[0]), None)).Outcome.Should().Be(CheckInOutcome.EventCancelled);
    }

    [Fact]
    public async Task Only_the_events_organizer_checks_in_and_exactly_one_of_qr_or_code_is_sent()
    {
        await PeopleAsync();
        var (eventId, _, tickets) = await BookedEventAsync();
        AtTheDoor();
        var service = CheckIns();

        (await RefusedAsync(() => service.CheckInAsync(_stranger, eventId, Qr(tickets[0]), None))).Code.Should().Be(ErrorCodes.ForbiddenEventAccess);
        (await RefusedAsync(() => service.ValidateAsync(_attendee, eventId, Qr(tickets[0]), None))).Code.Should().Be(ErrorCodes.ForbiddenEventAccess);
        (await RefusedAsync(() => service.CheckInAsync(_organizer, eventId, new CheckInInput(null, " "), None))).Code.Should().Be(ErrorCodes.ValidationFailed);
        (await RefusedAsync(() => service.CheckInAsync(_organizer, eventId, new CheckInInput("EFT1.x", "TK-22222-22222"), None)))
            .Code.Should().Be(ErrorCodes.ValidationFailed);
        (await Db.CheckIns.AnyAsync()).Should().BeFalse();
    }

    // ---- Correcting, listing, counting -------------------------------------------------------------

    [Fact]
    public async Task A_mistaken_check_in_is_undone_with_a_reason_and_the_ticket_admits_again()
    {
        await PeopleAsync();
        var (eventId, _, tickets) = await BookedEventAsync();
        AtTheDoor();
        var service = CheckIns();
        var first = (await service.CheckInAsync(_organizer, eventId, Qr(tickets[0]), None)).CheckIn!;

        (await RefusedAsync(() => service.ReverseAsync(_organizer, eventId, first.Id, "  ", None))).Code.Should().Be(ErrorCodes.ValidationFailed);
        (await RefusedAsync(() => service.ReverseAsync(_stranger, eventId, first.Id, "Mine.", None))).Code.Should().Be(ErrorCodes.ForbiddenEventAccess);
        var undone = await service.ReverseAsync(_organizer, eventId, first.Id, "Scanned the wrong person's phone.", None);
        (await RefusedAsync(() => service.ReverseAsync(_organizer, eventId, first.Id, "Again.", None))).Code.Should().Be(ErrorCodes.InvalidStatusTransition);

        undone.Should().Match<CheckInView>(c => c.Status == CheckInStatus.Reversed && c.CorrectionReason == "Scanned the wrong person's phone.");
        var second = await service.CheckInAsync(_organizer, eventId, Qr(tickets[0]), None);
        second.Admitted.Should().BeTrue();
        second.CheckIn!.Id.Should().NotBe(first.Id);
        (await Db.AuditLog.AsNoTracking().CountAsync(a => a.Action == AuditActions.CheckInReversed && a.EntityId == tickets[0].Id)).Should().Be(1);
    }

    [Fact]
    public async Task The_organizer_sees_check_ins_newest_first_and_the_head_count()
    {
        await PeopleAsync();
        var (eventId, _, tickets) = await BookedEventAsync(places: 3);
        AtTheDoor();
        var service = CheckIns();
        var first = (await service.CheckInAsync(_organizer, eventId, Qr(tickets[0]), None)).CheckIn!;
        _host.Clock.Now = _host.Clock.Now.AddMinutes(2);
        await service.CheckInAsync(_organizer, eventId, Typed(tickets[1].PublicCode), None);
        await service.ReverseAsync(_organizer, eventId, first.Id, "Wrong ticket.", None);

        var page = await service.ListAsync(_organizer, eventId, new PageRequest(1, 10), None);
        page.Items.Select(c => (c.TicketCode, c.Method, c.Status)).Should().Equal(
            (tickets[1].PublicCode, CheckInMethod.Manual, CheckInStatus.Active),
            (tickets[0].PublicCode, CheckInMethod.QrScan, CheckInStatus.Reversed));
        (await service.SummaryAsync(_organizer, eventId, None)).Should().Be(new CheckInSummary(ValidTickets: 3, CheckedIn: 1));
        (await RefusedAsync(() => service.ListAsync(_stranger, eventId, new PageRequest(), None))).Code.Should().Be(ErrorCodes.ForbiddenEventAccess);
    }

    [Fact]
    public async Task Tickets_are_found_by_name_email_code_or_booking_number_for_checking_in_by_hand()
    {
        await PeopleAsync();
        var (eventId, bookingId, tickets) = await BookedEventAsync(places: 2);
        var bookingNumber = await Db.Bookings.Where(b => b.Id == bookingId).Select(b => b.PublicBookingNumber).SingleAsync();
        AtTheDoor();
        var service = CheckIns();
        await service.CheckInAsync(_organizer, eventId, Qr(tickets[0]), None);

        var byName = await service.SearchAsync(_organizer, eventId, "Asha", None);
        byName.Should().HaveCount(2);
        byName.Single(c => c.TicketId == tickets[0].Id).CheckedInAtUtc.Should().Be(Start.AddMinutes(-30));
        byName.Single(c => c.TicketId == tickets[1].Id).CheckedInAtUtc.Should().BeNull();
        (await service.SearchAsync(_organizer, eventId, "asha@example", None)).Should().HaveCount(2);
        (await service.SearchAsync(_organizer, eventId, tickets[1].PublicCode.ToLowerInvariant(), None)).Should().ContainSingle()
            .Which.Should().Match<CheckInCandidate>(c => c.Code == tickets[1].PublicCode && c.BookingNumber == bookingNumber && c.AttendeeEmail == "asha@example.com");
        (await service.SearchAsync(_organizer, eventId, bookingNumber.Replace("-", " ", StringComparison.Ordinal), None)).Should().HaveCount(2);
        (await service.SearchAsync(_organizer, eventId, "Nobody", None)).Should().BeEmpty();

        (await RefusedAsync(() => service.SearchAsync(_organizer, eventId, "a", None))).Code.Should().Be(ErrorCodes.ValidationFailed);
        (await RefusedAsync(() => service.SearchAsync(_stranger, eventId, "Asha", None))).Code.Should().Be(ErrorCodes.ForbiddenEventAccess);
    }

    [Fact]
    public async Task Search_stays_within_the_event()
    {
        await PeopleAsync();
        var (door, _, _) = await BookedEventAsync(places: 1, title: "Door Night");
        var (_, _, elsewhere) = await BookedEventAsync(places: 1, title: "Another Night");

        (await CheckIns().SearchAsync(_organizer, door, elsewhere[0].PublicCode, None)).Should().BeEmpty();
        (await CheckIns().SearchAsync(_organizer, door, "Asha", None)).Should().ContainSingle();
    }

    // ---- The rules on their own --------------------------------------------------------------------

    [Theory]
    [InlineData(IssuedTicketStatus.Valid, BookingStatus.Confirmed, null, EventStatus.Published, false, CheckInOutcome.Admit)]
    [InlineData(IssuedTicketStatus.Valid, BookingStatus.Confirmed, PaymentStatus.PartiallyRefunded, EventStatus.Published, false, CheckInOutcome.Admit)]
    [InlineData(IssuedTicketStatus.Valid, BookingStatus.Confirmed, null, EventStatus.Unpublished, false, CheckInOutcome.Admit)]
    [InlineData(IssuedTicketStatus.Valid, BookingStatus.Confirmed, PaymentStatus.Refunded, EventStatus.Published, false, CheckInOutcome.Refunded)]
    [InlineData(IssuedTicketStatus.Void, BookingStatus.Cancelled, null, EventStatus.Published, false, CheckInOutcome.TicketVoid)]
    [InlineData(IssuedTicketStatus.Valid, BookingStatus.PaymentReview, null, EventStatus.Published, false, CheckInOutcome.TicketVoid)]
    [InlineData(IssuedTicketStatus.Valid, BookingStatus.Confirmed, null, EventStatus.Cancelled, false, CheckInOutcome.EventCancelled)]
    [InlineData(IssuedTicketStatus.Void, BookingStatus.Cancelled, null, EventStatus.Cancelled, false, CheckInOutcome.EventCancelled)]
    [InlineData(IssuedTicketStatus.Valid, BookingStatus.Confirmed, null, EventStatus.Completed, false, CheckInOutcome.EventOver)]
    [InlineData(IssuedTicketStatus.Valid, BookingStatus.Confirmed, null, EventStatus.Published, true, CheckInOutcome.AlreadyCheckedIn)]
    [InlineData(IssuedTicketStatus.Void, BookingStatus.Cancelled, null, EventStatus.Published, true, CheckInOutcome.TicketVoid)]
    public async Task Each_rule_in_its_order(
        IssuedTicketStatus ticketStatus, BookingStatus bookingStatus, PaymentStatus? payment, EventStatus eventStatus, bool checkedIn, CheckInOutcome expected)
    {
        await PeopleAsync();
        var (eventId, _, tickets) = await BookedEventAsync(places: 1);
        var ticket = tickets[0];
        if (ticketStatus == IssuedTicketStatus.Void)
        {
            ticket.Void("Cancelled.", Start);
        }
        var active = checkedIn ? new CheckIn(ticket, _organizer, CheckInMethod.QrScan, Start) : null;
        var subject = new CheckInSubject(eventId, ticket, bookingStatus, payment, eventStatus, Start, End, active);

        CheckInRules.Evaluate(subject, Start.AddMinutes(-30)).Should().Be(expected);
    }
}
