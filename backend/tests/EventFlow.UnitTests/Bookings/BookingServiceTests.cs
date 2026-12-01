using EventFlow.Api.Features.Bookings;
using EventFlow.Application.Bookings;
using EventFlow.Application.Catalog;
using EventFlow.Application.Inventory;
using EventFlow.Application.Organizers;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;
using EventFlow.Domain.Organizers;
using EventFlow.Infrastructure.Bookings;
using EventFlow.Infrastructure.Inventory;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.Inventory;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EventFlow.UnitTests.Bookings;

public sealed class BookingServiceTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly System.Text.Json.JsonSerializerOptions WebJson = new(System.Text.Json.JsonSerializerDefaults.Web);

    private readonly IdentityTestHost _host = new();
    private Guid _organizer;
    private Guid _attendee;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private AppDbContext Db => _host.Get<AppDbContext>();

    private IOrganizerEventService Events => _host.Get<IOrganizerEventService>();

    private FakeInventoryCounterStore Store { get; set; } = null!;

    private BookingService Bookings(BookingOptions? options = null)
    {
        Store = new FakeInventoryCounterStore(Db);
        var inventory = new InventoryReservationService(Db, Store, _host.Clock, NullLogger<InventoryReservationService>.Instance);
        return new BookingService(
            Db, _host.Get<IBookingPricingService>(), inventory, Store, _host.Clock,
            Options.Create(options ?? new BookingOptions()), TestTickets.Issuer(Db), TestNotifications.For(_host), NullLogger<BookingService>.Instance);
    }

    private async Task UsersAsync()
    {
        await _host.SeedAsync();
        _organizer = (await _host.RegisterAsync("organizer@example.com")).Id;
        await _host.Get<IOrganizerProfileService>().CreateAsync(
            _organizer, new OrganizerProfileDetails("KTM Tech Circle", null, null, null, null, null, null), None);
        _attendee = (await _host.RegisterAsync("asha@example.com")).Id; // named "Asha Rai"
    }

    private async Task<OrganizerEventView> DraftAsync(BookingModel model = BookingModel.TicketsOnly, int capacity = 100, DateTime? opens = null)
    {
        await UsersAsync();
        return await Events.CreateDraftAsync(_organizer, EventDraftTests.Valid(
            starts: new DateTime(2027, 3, 20, 9, 0, 0), ends: new DateTime(2027, 3, 20, 21, 0, 0), opens: opens,
            capacity: capacity, categoryId: Technology, bookingModel: model) with
        { Venue = EventLocationTests.Venue() }, None);
    }

    private Task<TicketTypeView> TicketAsync(
        Guid eventId, decimal price = 500m, int quantity = 10, TicketStatus status = TicketStatus.Active, DateTime? salesStart = null,
        int? min = null, int? max = null) =>
        _host.Get<ITicketTypeService>().CreateAsync(_organizer, eventId,
            TicketTypeTests.Details("General", price: price, quantity: quantity, status: status, salesStart: salesStart, min: min, max: max), None);

    private Task<OrganizerEventView> PublishAsync(Guid eventId) => Events.PublishAsync(_organizer, eventId, None);

    private static CreateBookingCommand Command(Guid eventId, string key, params SelectedLine[] lines) =>
        new(eventId, key, lines, null);

    private async Task<InventoryCounts> TicketCountsAsync(Guid id) =>
        (await Db.TicketTypes.AsNoTracking().SingleAsync(t => t.Id == id)).Counts;

    private async Task<InventoryCounts> EventCountsAsync(Guid id) =>
        (await Db.Events.AsNoTracking().SingleAsync(e => e.Id == id)).Counts;

    private static async Task<DomainException> RefusedAsync(Func<Task> act) => (await act.Should().ThrowAsync<DomainException>()).Which;

    // ---- Creating ------------------------------------------------------------------------------

    [Fact]
    public async Task A_free_booking_is_confirmed_and_takes_its_places_with_ledger_rows()
    {
        var e = await DraftAsync();
        var ticket = await TicketAsync(e.Id, price: 0m);
        await PublishAsync(e.Id);

        var (booking, replayed) = await Bookings().CreateAsync(_attendee, Command(e.Id, "checkout-free-0001", new SelectedLine(ticket.Id, null, 2)), None);

        replayed.Should().BeFalse();
        booking.Should().Match<BookingView>(b => b.Status == BookingStatus.Confirmed && !b.PaymentRequired && b.TotalAmount == 0m && b.ExpiresAtUtc == null);
        booking.Attendees.Should().HaveCount(2).And.OnlyContain(a => a.FullName == "Asha Rai" && a.Email == "asha@example.com");
        (await TicketCountsAsync(ticket.Id)).Should().Be(new InventoryCounts(10, 0, 2));
        (await EventCountsAsync(e.Id)).Should().Be(new InventoryCounts(100, 0, 2));
        var ledger = await Db.InventoryLedger.AsNoTracking().Where(l => l.BookingId == booking.Id).ToListAsync();
        ledger.Select(l => (l.Scope, l.Movement)).Should().BeEquivalentTo(new[]
        {
            (InventoryScope.Event, InventoryMovement.Reserve), (InventoryScope.TicketType, InventoryMovement.Reserve),
            (InventoryScope.Event, InventoryMovement.Confirm), (InventoryScope.TicketType, InventoryMovement.Confirm),
        });
        ledger.Should().OnlyContain(l => l.ReferenceId == booking.BookingNumber);
    }

    [Fact]
    public async Task A_paid_booking_holds_its_places_until_the_deadline_at_server_prices()
    {
        var e = await DraftAsync();
        var ticket = await TicketAsync(e.Id, price: 500m);
        await PublishAsync(e.Id);

        var (booking, _) = await Bookings().CreateAsync(_attendee, Command(e.Id, "checkout-paid-0001", new SelectedLine(ticket.Id, null, 3)), None);

        booking.Status.Should().Be(BookingStatus.PendingPayment);
        booking.TotalAmount.Should().Be(1500m);
        booking.ExpiresAtUtc.Should().Be(_host.Clock.Now + TimeSpan.FromMinutes(15));
        (await TicketCountsAsync(ticket.Id)).Should().Be(new InventoryCounts(10, 3, 0));

        var saved = await Db.Bookings.AsNoTracking().Include(b => b.History).SingleAsync(b => b.Id == booking.Id);
        saved.Policy.PolicyVersion.Should().Be(1);
        saved.StartsAtUtc.Should().Be(e.StartsAt.Utc);
        saved.History.Should().ContainSingle().Which.ChangedByUserId.Should().Be(_attendee);
    }

    // ---- Idempotency ---------------------------------------------------------------------------

    [Fact]
    public async Task Retrying_with_the_same_key_returns_the_same_booking_and_takes_nothing_more()
    {
        var e = await DraftAsync();
        var ticket = await TicketAsync(e.Id);
        await PublishAsync(e.Id);
        var command = Command(e.Id, "checkout-retry-0001", new SelectedLine(ticket.Id, null, 2));

        var (first, _) = await Bookings().CreateAsync(_attendee, command, None);
        var (again, replayed) = await Bookings().CreateAsync(_attendee, command, None);

        replayed.Should().BeTrue();
        again.Should().BeEquivalentTo(first);
        (await Db.Bookings.CountAsync()).Should().Be(1);
        (await TicketCountsAsync(ticket.Id)).Should().Be(new InventoryCounts(10, 2, 0));
        Store.Calls.Should().BeEmpty("a replay never touches inventory");
    }

    [Fact]
    public async Task A_key_is_per_user_and_cannot_be_reused_for_a_different_booking()
    {
        var e = await DraftAsync();
        var ticket = await TicketAsync(e.Id);
        await PublishAsync(e.Id);
        await Bookings().CreateAsync(_attendee, Command(e.Id, "checkout-reuse-0001", new SelectedLine(ticket.Id, null, 2)), None);

        (await RefusedAsync(() => Bookings().CreateAsync(_attendee, Command(e.Id, "checkout-reuse-0001", new SelectedLine(ticket.Id, null, 1)), None)))
            .Code.Should().Be(ErrorCodes.DuplicateRequest);

        // Another user's identical key is a different checkout.
        var (other, replayed) = await Bookings().CreateAsync(_organizer, Command(e.Id, "checkout-reuse-0001", new SelectedLine(ticket.Id, null, 1)), None);
        replayed.Should().BeFalse();
        other.Attendees.Should().OnlyContain(a => a.Email == "organizer@example.com");
    }

    [Fact]
    public async Task A_retry_that_loses_the_race_to_its_twin_gets_the_twins_booking_not_an_error()
    {
        var e = await DraftAsync();
        var ticket = await TicketAsync(e.Id, quantity: 10);
        await PublishAsync(e.Id);
        var command = Command(e.Id, "checkout-twins-0001", new SelectedLine(ticket.Id, null, 8));
        var service = Bookings();
        BookingView? twin = null;
        // The identical request, sent at the same moment, finishes first and takes 8 of the 10 places...
        Store.BeforeFirstMove = async () =>
        {
            await using var other = _host.NewScope();
            var otherDb = other.ServiceProvider.GetRequiredService<AppDbContext>();
            var otherStore = new FakeInventoryCounterStore(otherDb);
            var otherService = new BookingService(
                otherDb, other.ServiceProvider.GetRequiredService<IBookingPricingService>(),
                new InventoryReservationService(otherDb, otherStore, _host.Clock, NullLogger<InventoryReservationService>.Instance),
                otherStore, _host.Clock, Options.Create(new BookingOptions()), TestTickets.Issuer(otherDb), TestNotifications.For(_host), NullLogger<BookingService>.Instance);
            twin = (await otherService.CreateAsync(_attendee, command, None)).Booking;
        };
        // ...so this attempt finds only 2 left.
        Store.RefuseOn = (InventoryScope.Event, e.Id);

        var (booking, replayed) = await service.CreateAsync(_attendee, command, None);

        replayed.Should().BeTrue();
        booking.Id.Should().Be(twin!.Id);
        (await Db.Bookings.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task A_key_is_required()
    {
        var e = await DraftAsync();
        var ticket = await TicketAsync(e.Id);
        await PublishAsync(e.Id);

        (await RefusedAsync(() => Bookings().CreateAsync(_attendee, Command(e.Id, "  ", new SelectedLine(ticket.Id, null, 1)), None)))
            .Errors.Should().ContainKey("idempotencyKey");
    }

    // ---- Rules -----------------------------------------------------------------------------------

    [Fact]
    public async Task Not_enough_places_refuses_the_booking_and_changes_nothing()
    {
        var e = await DraftAsync();
        var ticket = await TicketAsync(e.Id, quantity: 3);
        await PublishAsync(e.Id);
        await Bookings().CreateAsync(_organizer, Command(e.Id, "checkout-full-0000", new SelectedLine(ticket.Id, null, 2)), None);

        (await RefusedAsync(() => Bookings().CreateAsync(_attendee, Command(e.Id, "checkout-full-0001", new SelectedLine(ticket.Id, null, 2)), None)))
            .Code.Should().Be(ErrorCodes.TicketSoldOut);

        (await Db.Bookings.CountAsync()).Should().Be(1);
        (await TicketCountsAsync(ticket.Id)).Should().Be(new InventoryCounts(3, 2, 0));
    }

    [Fact]
    public async Task Paused_and_not_yet_on_sale_tickets_are_refused_by_line()
    {
        var e = await DraftAsync();
        var paused = await TicketAsync(e.Id, status: TicketStatus.Paused);
        var later = await _host.Get<ITicketTypeService>().CreateAsync(_organizer, e.Id,
            TicketTypeTests.Details("Late release", price: 500m, quantity: 10, salesStart: new DateTime(2027, 3, 1, 9, 0, 0)), None);
        await TicketAsync(e.Id);
        await PublishAsync(e.Id);

        var error = await RefusedAsync(() => Bookings().CreateAsync(_attendee,
            Command(e.Id, "checkout-sale-0001", new SelectedLine(paused.Id, null, 1), new SelectedLine(later.Id, null, 1)), None));

        error.Code.Should().Be(ErrorCodes.NotOnSale);
        error.Errors["lines[0].ticketTypeId"].Should().Equal("General: sales are paused.");
        error.Errors["lines[1].ticketTypeId"].Should().Equal("Late release: sales have not started yet.");
    }

    [Fact]
    public async Task The_event_must_be_open_for_booking()
    {
        var draft = await DraftAsync(opens: new DateTime(2027, 3, 1, 9, 0, 0));
        var ticket = await TicketAsync(draft.Id);
        var command = Command(draft.Id, "checkout-window-0001", new SelectedLine(ticket.Id, null, 1));

        (await RefusedAsync(() => Bookings().CreateAsync(_attendee, command, None))).Code.Should().Be(ErrorCodes.NotFound);
        await PublishAsync(draft.Id);
        (await RefusedAsync(() => Bookings().CreateAsync(_attendee, command, None))).Code.Should().Be(ErrorCodes.BookingWindowClosed);
        await Events.CancelAsync(_organizer, draft.Id, "The venue is closed for repairs.", None);
        (await RefusedAsync(() => Bookings().CreateAsync(_attendee, command, None))).Code.Should().Be(ErrorCodes.EventNotBookable);
    }

    [Fact]
    public async Task Hidden_tickets_cannot_be_booked()
    {
        var e = await DraftAsync();
        await TicketAsync(e.Id);
        var hidden = await TicketAsync(e.Id, status: TicketStatus.Hidden);
        await PublishAsync(e.Id);

        (await RefusedAsync(() => Bookings().CreateAsync(_attendee, Command(e.Id, "checkout-hidden-0001", new SelectedLine(hidden.Id, null, 1)), None)))
            .Errors.Should().ContainKey("lines[0].ticketTypeId");
    }

    // ---- Quantity limits ------------------------------------------------------------------------

    [Fact]
    public async Task Each_order_must_respect_the_tickets_minimum_and_maximum()
    {
        var e = await DraftAsync();
        var ticket = await TicketAsync(e.Id, quantity: 20, min: 2, max: 4);
        await PublishAsync(e.Id);

        var tooFew = await RefusedAsync(() => Bookings().CreateAsync(_attendee, Command(e.Id, "checkout-min-0001", new SelectedLine(ticket.Id, null, 1)), None));
        tooFew.Code.Should().Be(ErrorCodes.BookingLimitExceeded);
        tooFew.Errors["lines[0].quantity"].Should().Equal("General: book at least 2 per order.");
        (await RefusedAsync(() => Bookings().CreateAsync(_attendee, Command(e.Id, "checkout-max-0001", new SelectedLine(ticket.Id, null, 5)), None)))
            .Errors["lines[0].quantity"].Should().Equal("General: book at most 4 per order.");
        (await TicketCountsAsync(ticket.Id)).Should().Be(new InventoryCounts(20, 0, 0));
    }

    [Fact]
    public async Task A_person_cannot_split_an_order_to_get_past_the_maximum()
    {
        var e = await DraftAsync();
        var ticket = await TicketAsync(e.Id, quantity: 20, max: 4);
        await PublishAsync(e.Id);

        await Bookings().CreateAsync(_attendee, Command(e.Id, "checkout-split-0001", new SelectedLine(ticket.Id, null, 3)), None);
        var refused = await RefusedAsync(() => Bookings().CreateAsync(_attendee, Command(e.Id, "checkout-split-0002", new SelectedLine(ticket.Id, null, 2)), None));

        refused.Errors["lines[0].quantity"].Should().Equal("General: at most 4 per person and you already have 3, so you can add 1 more.");
        await Bookings().CreateAsync(_attendee, Command(e.Id, "checkout-split-0003", new SelectedLine(ticket.Id, null, 1)), None);
        Store.Locks.Should().Equal($"booking-limits:{_attendee:N}:{e.Id:N}");
        // Someone else has their own allowance.
        await Bookings().CreateAsync(_organizer, Command(e.Id, "checkout-split-0004", new SelectedLine(ticket.Id, null, 4)), None);
    }

    [Fact]
    public async Task Expired_and_cancelled_bookings_no_longer_count_against_the_person()
    {
        var e = await DraftAsync();
        var ticket = await TicketAsync(e.Id, quantity: 20, max: 4);
        await PublishAsync(e.Id);
        var (unpaid, _) = await Bookings().CreateAsync(_attendee, Command(e.Id, "checkout-gone-0001", new SelectedLine(ticket.Id, null, 4)), None);

        // The hold has run out (even before the expiry job has released it).
        _host.Clock.Now = unpaid.ExpiresAtUtc!.Value;
        var (second, _) = await Bookings().CreateAsync(_attendee, Command(e.Id, "checkout-gone-0002", new SelectedLine(ticket.Id, null, 4)), None);

        var booking = await Db.Bookings.SingleAsync(b => b.Id == second.Id);
        booking.Cancel(_host.Clock.Now, BookingActor.Attendee, _attendee);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();

        await Bookings().CreateAsync(_attendee, Command(e.Id, "checkout-gone-0003", new SelectedLine(ticket.Id, null, 4)), None);
    }

    [Fact]
    public async Task The_platform_cap_limits_one_persons_places_at_an_event()
    {
        var e = await DraftAsync();
        var ticket = await TicketAsync(e.Id, quantity: 20, max: 10);
        await PublishAsync(e.Id);
        var options = new BookingOptions { MaxPlacesPerUserPerEvent = 5 };

        (await RefusedAsync(() => Bookings(options).CreateAsync(_attendee, Command(e.Id, "checkout-cap-0001", new SelectedLine(ticket.Id, null, 6)), None)))
            .Errors["lines"].Should().Equal("One person can hold at most 5 places at this event; you already have 0.");
        (await Db.Bookings.CountAsync()).Should().Be(0);
    }

    [Theory]
    [InlineData(0, 100, "ReservationMinutes")]
    [InlineData(15, 0, "MaxPlacesPerUserPerEvent")]
    [InlineData(15, 1001, "MaxPlacesPerUserPerEvent")]
    public void Wrong_booking_settings_stop_the_app_from_starting(int minutes, int maxPlaces, string named)
    {
        var result = new BookingOptionsValidator().Validate(null, new BookingOptions { ReservationMinutes = minutes, MaxPlacesPerUserPerEvent = maxPlaces });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain(named);
    }

    // ---- Slots, combined lines and attendee forms ----------------------------------------------

    [Fact]
    public async Task A_ticket_with_a_slot_takes_both_and_the_deadline_counts_from_the_slot()
    {
        var e = await DraftAsync(BookingModel.TicketsAndSlots);
        var pass = await TicketAsync(e.Id, price: 1500m);
        var workshop = await _host.Get<ISlotService>().CreateAsync(_organizer, e.Id,
            EventSlotTests.Details("Workshop A", startHour: 14, endHour: 16, capacity: 5, price: null, currency: null), None);
        await PublishAsync(e.Id);

        var (booking, _) = await Bookings().CreateAsync(_attendee, Command(e.Id, "checkout-combo-0001", new SelectedLine(pass.Id, workshop.Id, 2)), None);

        booking.Items.Single().Description.Should().Be("General · Workshop A · Sat 20 Mar 2027 14:00");
        (await TicketCountsAsync(pass.Id)).Reserved.Should().Be(2);
        (await Db.EventSlots.AsNoTracking().SingleAsync(s => s.Id == workshop.Id)).Counts.Reserved.Should().Be(2);
        (await Db.Bookings.AsNoTracking().SingleAsync()).StartsAtUtc.Should().Be(workshop.StartsAt.Utc);
    }

    [Fact]
    public async Task Every_attendee_forms_need_each_persons_details_and_store_their_answers()
    {
        var e = await DraftAsync();
        var ticket = await TicketAsync(e.Id);
        var form = await _host.Get<IAttendeeFormService>().ReplaceAsync(_organizer, e.Id,
            new AttendeeFormDetails(AttendeeDetailsMode.EveryAttendee, [AttendeeFormTests.Choice()]), "0", None);
        await PublishAsync(e.Id);
        var size = form.Questions.Single().Id;

        (await RefusedAsync(() => Bookings().CreateAsync(_attendee, Command(e.Id, "checkout-form-0001", new SelectedLine(ticket.Id, null, 2)), None)))
            .Errors.Should().ContainKey("lines[0]");
        (await Db.Bookings.CountAsync()).Should().Be(0);

        var (booking, _) = await Bookings().CreateAsync(_attendee, new CreateBookingCommand(e.Id, "checkout-form-0002", [new SelectedLine(ticket.Id, null, 2)],
        [
            new AttendeeSubmission(0, "Asha Rai", "asha@example.com", null, [new AnswerInput(size, ["m"])]),
            new AttendeeSubmission(0, "Bikash Thapa", "bikash@example.com", null, [new AnswerInput(size, ["L"])]),
        ]), None);

        booking.Attendees.Select(a => (a.FullName, a.Answers.Single().Value)).Should().Equal(("Asha Rai", "M"), ("Bikash Thapa", "L"));
        var reloaded = await Db.Attendees.AsNoTracking().Include(a => a.Answers).Where(a => a.BookingId == booking.Id).OrderBy(a => a.Position).ToListAsync();
        reloaded.Select(a => a.FullName).Should().Equal("Asha Rai", "Bikash Thapa");
        reloaded[0].UserId.Should().Be(_attendee);
        reloaded[1].UserId.Should().BeNull();
    }

    // ---- Request mapping -----------------------------------------------------------------------

    [Fact]
    public void The_key_may_come_in_the_header_or_the_body_but_not_two_different_ones()
    {
        new CreateBookingRequest { IdempotencyKeyHeader = "header-key-0001" }.ToCommand().IdempotencyKey.Should().Be("header-key-0001");
        new CreateBookingRequest { IdempotencyKey = "body-key-0001" }.ToCommand().IdempotencyKey.Should().Be("body-key-0001");

        var act = () => new CreateBookingRequest { IdempotencyKey = "a-key-00001", IdempotencyKeyHeader = "b-key-00001" }.ToCommand();
        act.Should().Throw<DomainException>().Which.Errors.Should().ContainKey("idempotencyKey");
    }

    [Fact]
    public void Answers_accept_text_numbers_booleans_and_lists()
    {
        static AnswerRequest Parse(string json) => System.Text.Json.JsonSerializer.Deserialize<AnswerRequest>(json, WebJson)!;

        Parse("""{"value":"M"}""").ToInput().Values.Should().Equal("M");
        Parse("""{"value":30.5}""").ToInput().Values.Should().Equal("30.5");
        Parse("""{"value":true}""").ToInput().Values.Should().Equal("true");
        Parse("""{"values":["Vegan","Vegetarian"]}""").ToInput().Values.Should().Equal("Vegan", "Vegetarian");
        Parse("""{}""").ToInput().Values.Should().BeEmpty();
    }
}
