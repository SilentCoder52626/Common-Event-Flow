using EventFlow.Application.Catalog;
using EventFlow.Application.Inventory;
using EventFlow.Application.Organizers;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;
using EventFlow.Domain.Organizers;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;

namespace EventFlow.UnitTests.Inventory;

public sealed class EventAvailabilityServiceTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly IdentityTestHost _host = new();
    private Guid _owner;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private IEventAvailabilityService Availability => _host.Get<IEventAvailabilityService>();

    private IOrganizerEventService Events => _host.Get<IOrganizerEventService>();

    private async Task<Guid> DraftAsync(BookingModel model = BookingModel.TicketsOnly, int? capacity = 10)
    {
        await _host.SeedAsync();
        _owner = (await _host.RegisterAsync()).Id;
        await _host.Get<IOrganizerProfileService>().CreateAsync(
            _owner, new OrganizerProfileDetails("KTM Tech", null, null, null, null, null, null), None);
        return (await Events.CreateDraftAsync(_owner,
            EventDraftTests.Valid(categoryId: Technology, bookingModel: model, capacity: capacity) with { Venue = EventLocationTests.Venue() }, None)).Id;
    }

    private Task<TicketTypeView> TicketAsync(Guid eventId, string name, int quantity, TicketStatus status = TicketStatus.Active, int? min = null) =>
        _host.Get<ITicketTypeService>().CreateAsync(_owner, eventId, TicketTypeTests.Details(name, quantity: quantity, status: status, min: min), None);

    private async Task HoldAsync<T>(Guid id, int reserved, int confirmed) where T : class
    {
        var db = _host.Get<AppDbContext>();
        TestInventory.Hold((await db.FindAsync<T>(id))!, reserved, confirmed);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    [Fact]
    public async Task Drafts_and_unpublished_events_are_not_found_like_unknown_ids()
    {
        var id = await DraftAsync();
        await TicketAsync(id, "General", 5);

        (await FailsAsync(() => Availability.GetAsync(id, None))).Type.Should().Be(ErrorType.NotFound);
        await Events.PublishAsync(_owner, id, None);
        await Events.UnpublishAsync(_owner, id, None);
        (await FailsAsync(() => Availability.GetAsync(id, None))).Type.Should().Be(ErrorType.NotFound);
        (await FailsAsync(() => Availability.GetAsync(Guid.NewGuid(), None))).Type.Should().Be(ErrorType.NotFound);
    }

    [Fact]
    public async Task A_published_event_shows_public_tickets_with_places_left()
    {
        var id = await DraftAsync(capacity: 16);
        await TicketAsync(id, "General", 6);
        await TicketAsync(id, "Crew", 4, TicketStatus.Hidden);
        await TicketAsync(id, "VIP", 4, TicketStatus.Paused);
        await Events.PublishAsync(_owner, id, None);

        var view = await Availability.GetAsync(id, None);

        view.BookingState.Should().Be(EventBookingState.Open);
        view.IsBookable.Should().BeTrue();
        view.PlacesLeft.Should().Be(16);
        view.BookingClosesAt.Local.Should().Be(new DateTimeOffset(2027, 3, 20, 18, 0, 0, new TimeSpan(5, 45, 0)));
        view.Tickets.Select(t => (t.Name, t.PlacesLeft, t.SaleState)).Should().Equal(
            ("General", 6, SaleState.OnSale), ("VIP", 4, SaleState.Paused));
        view.Tickets.Should().NotContain(t => t.Name == "Crew", "hidden tickets are not public");
        view.CheckedAtUtc.Should().Be(_host.Clock.Now);
    }

    [Fact]
    public async Task Places_left_follow_bookings_and_are_capped_by_the_event()
    {
        var id = await DraftAsync(capacity: 12);
        var a = await TicketAsync(id, "Ticket A", 6);
        var b = await TicketAsync(id, "Ticket B", 6, min: 2);
        await Events.PublishAsync(_owner, id, None);
        // After publishing, the organizer cuts the venue to 10 places: now the event is the tighter limit.
        var current = await Events.GetAsync(_owner, id, None);
        await Events.UpdateDetailsAsync(_owner, id, EventDraftTests.Valid(categoryId: Technology, capacity: 10), current.Version, None);

        await HoldAsync<TicketType>(a.Id, reserved: 2, confirmed: 3);
        await HoldAsync<TicketType>(b.Id, reserved: 0, confirmed: 4);
        await HoldAsync<Event>(id, reserved: 2, confirmed: 7);

        var view = await Availability.GetAsync(id, None);

        view.PlacesLeft.Should().Be(1);
        view.Tickets.Single(t => t.Id == a.Id).Should().Match<TicketAvailabilityView>(t => t.PlacesLeft == 1 && t.SaleState == SaleState.OnSale);
        view.Tickets.Single(t => t.Id == b.Id).Should().Match<TicketAvailabilityView>(t => t.PlacesLeft == 1 && t.SaleState == SaleState.SoldOut,
            "the ticket has 2 left but the event only 1, and this ticket sells at least two");
        view.IsBookable.Should().BeTrue();

        await HoldAsync<TicketType>(a.Id, reserved: 3, confirmed: 3);
        await HoldAsync<Event>(id, reserved: 3, confirmed: 7);
        var full = await Availability.GetAsync(id, None);
        full.IsBookable.Should().BeFalse();
        full.Tickets.Should().OnlyContain(t => t.SaleState == SaleState.SoldOut && t.PlacesLeft == 0);
    }

    [Fact]
    public async Task Combined_events_need_both_a_ticket_and_a_slot_on_sale()
    {
        var id = await DraftAsync(BookingModel.TicketsAndSlots, capacity: 50);
        await TicketAsync(id, "General", 50);
        var slots = _host.Get<ISlotService>();
        var a = await slots.CreateAsync(_owner, id, EventSlotTests.Details("Workshop A", 18, 19, 4, null, null), None);
        var b = await slots.CreateAsync(_owner, id, EventSlotTests.Details("Workshop B", 19, 20, 4, null, null), None);
        await Events.PublishAsync(_owner, id, None);

        (await Availability.GetAsync(id, None)).IsBookable.Should().BeTrue();

        await slots.CloseAsync(_owner, id, a.Id, None);
        await slots.CancelAsync(_owner, id, b.Id, "The trainer is unwell this week.", None);
        var view = await Availability.GetAsync(id, None);

        view.IsBookable.Should().BeFalse("no workshop can be chosen");
        view.Slots.Select(s => (s.Name, s.SaleState)).Should().Equal(("Workshop A", SaleState.Closed), ("Workshop B", SaleState.Cancelled));
        view.Slots[1].CancellationReason.Should().Be("The trainer is unwell this week.");
        view.Slots[0].StartsAt.Local.Hour.Should().Be(18);
    }

    [Fact]
    public async Task Cancelled_events_stay_visible_but_take_no_bookings()
    {
        var id = await DraftAsync();
        await TicketAsync(id, "General", 5);
        await Events.PublishAsync(_owner, id, None);
        await Events.CancelAsync(_owner, id, "The venue flooded and is closed for repairs.", None);

        var view = await Availability.GetAsync(id, None);

        view.Status.Should().Be(EventStatus.Cancelled);
        view.BookingState.Should().Be(EventBookingState.Cancelled);
        view.IsBookable.Should().BeFalse();
        view.Tickets.Should().OnlyContain(t => t.SaleState == SaleState.Cancelled);
    }

    [Fact]
    public async Task Once_booking_closes_nothing_is_on_sale()
    {
        var id = await DraftAsync();
        await TicketAsync(id, "General", 5);
        await Events.PublishAsync(_owner, id, None);
        _host.Clock.Now = new DateTimeOffset(2027, 3, 20, 12, 15, 0, TimeSpan.Zero); // the event starts

        var view = await Availability.GetAsync(id, None);

        view.BookingState.Should().Be(EventBookingState.Closed);
        view.Tickets.Single().SaleState.Should().Be(SaleState.SalesEnded);
    }

    [Fact]
    public async Task Events_without_an_overall_limit_report_no_event_places()
    {
        var id = await DraftAsync(capacity: null);
        await TicketAsync(id, "General", 5);
        await Events.PublishAsync(_owner, id, None);

        var view = await Availability.GetAsync(id, None);

        view.PlacesLeft.Should().BeNull();
        view.Tickets.Single().PlacesLeft.Should().Be(5);
    }

    private static async Task<DomainException> FailsAsync(Func<Task> act) => (await act.Should().ThrowAsync<DomainException>()).Which;
}
