using EventFlow.Api.Features.Events;
using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Inventory;
using EventFlow.Application.Organizers;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Inventory;
using EventFlow.Domain.Organizers;
using EventFlow.Infrastructure.Catalog;
using EventFlow.Infrastructure.Persistence;
using EventFlow.UnitTests.Catalog;
using EventFlow.UnitTests.Inventory;
using EventFlow.UnitTests.TestDoubles;
using FluentAssertions;

namespace EventFlow.UnitTests.Discovery;

public sealed class EventSearchTests : IAsyncDisposable
{
    private static readonly Guid Technology = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000001");
    private static readonly Guid Business = Guid.Parse("0b6c1f0a-1d1e-4c51-9a01-000000000002");
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly IdentityTestHost _host = new();
    private Guid _owner;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private IOrganizerEventService Events => _host.Get<IOrganizerEventService>();

    private async Task OrganizerAsync()
    {
        await _host.SeedAsync();
        _owner = (await _host.RegisterAsync()).Id;
        await _host.Get<IOrganizerProfileService>().CreateAsync(
            _owner, new OrganizerProfileDetails("KTM Tech Circle", null, null, null, null, null, null), None);
    }

    /// <summary>A published event with one ticket (or slot) at the given price, on the given day of March 2027.</summary>
    private async Task<OrganizerEventView> PublishedAsync(
        string title,
        int day = 20,
        decimal price = 500m,
        int quantity = 50,
        Guid? category = null,
        string city = "Kathmandu",
        string country = "NP",
        EventMode mode = EventMode.Physical,
        BookingModel model = BookingModel.TicketsOnly,
        string? summary = null,
        DateTime? opens = null,
        bool publish = true)
    {
        var details = EventDraftTests.Valid(
                title: title,
                starts: new DateTime(2027, 3, day, 18, 0, 0),
                ends: new DateTime(2027, 3, day, 21, 0, 0),
                opens: opens,
                categoryId: category ?? Technology,
                bookingModel: model,
                mode: mode) with
        {
            Summary = summary,
            Venue = mode == EventMode.Online ? null : EventLocationTests.Venue(country) with { City = city },
            Online = mode == EventMode.Physical ? null : EventLocationTests.Online(),
        };
        var e = await Events.CreateDraftAsync(_owner, details, None);
        if (model == BookingModel.SlotsOnly)
        {
            await _host.Get<ISlotService>().CreateAsync(_owner, e.Id,
                EventSlotTests.Details(startHour: 18, endHour: 19, capacity: quantity, price: price) with
                {
                    StartsAtLocal = new DateTime(2027, 3, day, 18, 0, 0),
                    EndsAtLocal = new DateTime(2027, 3, day, 19, 0, 0),
                }, None);
        }
        else
        {
            await _host.Get<ITicketTypeService>().CreateAsync(_owner, e.Id, TicketTypeTests.Details("General", price: price, quantity: quantity), None);
        }
        return publish ? await Events.PublishAsync(_owner, e.Id, None) : e;
    }

    private Task<PagedResult<EventCard>> SearchAsync(EventSearchCriteria? criteria = null, int page = 1, int size = 20) =>
        _host.Get<IEventDiscoveryService>().SearchAsync(criteria ?? new EventSearchCriteria(), new PageRequest(page, size), None);

    private async Task<string[]> TitlesAsync(EventSearchCriteria? criteria = null) =>
        (await SearchAsync(criteria)).Items.Select(c => c.Title).ToArray();

    private async Task HoldAsync(Guid ticketOrSlotOwnerEvent, int confirmed)
    {
        var db = _host.Get<AppDbContext>();
        foreach (var t in db.TicketTypes.Where(t => t.EventId == ticketOrSlotOwnerEvent))
        {
            TestInventory.Hold(t, 0, confirmed);
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    // ---- What is listed ---------------------------------------------------------------------------

    [Fact]
    public async Task Only_published_events_that_have_not_ended_are_listed_soonest_first()
    {
        await OrganizerAsync();
        await PublishedAsync("Later Meetup", day: 25);
        await PublishedAsync("Sooner Meetup", day: 20);
        await PublishedAsync("Draft Meetup", day: 21, publish: false);
        var hidden = await PublishedAsync("Unpublished Meetup", day: 22);
        await Events.UnpublishAsync(_owner, hidden.Id, None);
        var cancelled = await PublishedAsync("Cancelled Meetup", day: 23);
        await Events.CancelAsync(_owner, cancelled.Id, "The venue flooded and is closed.", None);

        (await TitlesAsync()).Should().Equal("Sooner Meetup", "Later Meetup");

        _host.Clock.Now = new DateTimeOffset(2027, 3, 22, 0, 0, 0, TimeSpan.Zero); // the 20th is over
        (await TitlesAsync()).Should().Equal("Later Meetup");
    }

    [Fact]
    public async Task Results_are_paged_with_a_total()
    {
        await OrganizerAsync();
        for (var day = 10; day < 15; day++)
        {
            await PublishedAsync($"Meetup {day}", day: day);
        }

        var second = await SearchAsync(page: 2, size: 2);

        second.TotalCount.Should().Be(5);
        second.TotalPages.Should().Be(3);
        second.Items.Select(c => c.Title).Should().Equal("Meetup 12", "Meetup 13");
    }

    // ---- Filters -----------------------------------------------------------------------------------

    [Fact]
    public async Task Text_matches_title_or_summary_ignoring_case_and_wildcards()
    {
        await OrganizerAsync();
        await PublishedAsync("Kathmandu Design Sprint", summary: "Hands-on UX work.");
        await PublishedAsync("Startup Night", summary: "Pitch to 100% real investors.");
        await PublishedAsync("Data Science Day");

        (await TitlesAsync(new(Text: "design"))).Should().Equal("Kathmandu Design Sprint");
        (await TitlesAsync(new(Text: "  ux "))).Should().Equal("Kathmandu Design Sprint");
        (await TitlesAsync(new(Text: "100%"))).Should().Equal("Startup Night");
        // A % in the text is a literal percent sign, not "match anything".
        (await TitlesAsync(new(Text: "%"))).Should().Equal("Startup Night");
        (await TitlesAsync(new(Text: "_"))).Should().BeEmpty();
    }

    [Fact]
    public async Task Category_city_country_and_mode_narrow_the_list()
    {
        await OrganizerAsync();
        await PublishedAsync("KTM Tech", day: 20);
        await PublishedAsync("Pokhara Business", day: 21, category: Business, city: "Pokhara");
        await PublishedAsync("Delhi Tech", day: 22, city: "New Delhi", country: "IN");
        await PublishedAsync("Webinar", day: 23, mode: EventMode.Online);
        await PublishedAsync("Hybrid Summit", day: 24, mode: EventMode.Hybrid);

        (await TitlesAsync(new(CategorySlug: "Business-Professional"))).Should().Equal("Pokhara Business");
        (await TitlesAsync(new(City: "pokhara"))).Should().Equal("Pokhara Business");
        (await TitlesAsync(new(CountryCode: "in"))).Should().Equal("Delhi Tech");
        (await TitlesAsync(new(Modes: [EventMode.Online, EventMode.Hybrid]))).Should().Equal("Webinar", "Hybrid Summit");
        (await TitlesAsync(new(CategorySlug: "technology", City: "Kathmandu"))).Should().Equal("KTM Tech", "Hybrid Summit");
    }

    [Fact]
    public async Task A_date_range_finds_events_that_overlap_it()
    {
        await OrganizerAsync();
        await PublishedAsync("Early", day: 10);
        await PublishedAsync("Middle", day: 15);
        await PublishedAsync("Late", day: 20);

        // 15 March 2027 18:00-21:00 Kathmandu is 12:15-15:15 UTC.
        var criteria = new EventSearchCriteria(
            From: new DateTimeOffset(2027, 3, 15, 13, 0, 0, TimeSpan.Zero),
            To: new DateTimeOffset(2027, 3, 18, 0, 0, 0, TimeSpan.Zero));
        // Middle (12:15-15:15 UTC) is still running at 'from' (13:00), so it overlaps the range.
        (await TitlesAsync(criteria)).Should().Equal("Middle");
    }

    [Fact]
    public async Task Price_filters_use_the_cheapest_public_ticket_or_slot()
    {
        await OrganizerAsync();
        await PublishedAsync("Free Meetup", price: 0m);
        await PublishedAsync("Paid Conference", day: 21, price: 2500m);
        var mixed = await PublishedAsync("Mixed Workshop", day: 22, price: 1000m);
        await _host.Get<ITicketTypeService>().CreateAsync(_owner, mixed.Id, TicketTypeTests.Details("Student", price: 0m, quantity: 10, status: TicketStatus.Hidden), None);
        await PublishedAsync("Free Yoga Slots", day: 23, price: 0m, model: BookingModel.SlotsOnly);

        (await TitlesAsync(new(Price: PriceFilter.Free))).Should().Equal("Free Meetup", "Free Yoga Slots");
        (await TitlesAsync(new(Price: PriceFilter.Paid))).Should().Equal("Paid Conference", "Mixed Workshop");
    }

    [Fact]
    public async Task Availability_reflects_open_booking_and_places_left()
    {
        await OrganizerAsync();
        await PublishedAsync("Open Meetup", day: 20);
        var full = await PublishedAsync("Sold Out Meetup", day: 21, quantity: 10);
        await HoldAsync(full.Id, confirmed: 10);
        await PublishedAsync("Not Yet Open", day: 22, opens: new DateTime(2027, 3, 1, 9, 0, 0));

        var all = await SearchAsync();
        all.Items.ToDictionary(c => c.Title, c => c.HasAvailability).Should().Equal(new Dictionary<string, bool>
        {
            ["Open Meetup"] = true,
            ["Sold Out Meetup"] = false,
            ["Not Yet Open"] = false,
        });
        (await TitlesAsync(new(AvailableOnly: true))).Should().Equal("Open Meetup");

        _host.Clock.Now = new DateTimeOffset(2027, 3, 2, 0, 0, 0, TimeSpan.Zero); // booking has opened
        (await TitlesAsync(new(AvailableOnly: true))).Should().Equal("Open Meetup", "Not Yet Open");
    }

    // ---- Cards ------------------------------------------------------------------------------------

    [Fact]
    public async Task Cards_carry_what_a_listing_shows_and_nothing_private()
    {
        await OrganizerAsync();
        await PublishedAsync("Hybrid Summit", mode: EventMode.Hybrid, price: 750m, summary: "Two tracks.");

        var card = (await SearchAsync()).Items.Single();

        card.Category.Slug.Should().Be("technology");
        card.City.Should().Be("Kathmandu");
        card.CountryCode.Should().Be("NP");
        card.FromPrice.Should().Be(750m);
        card.CurrencyCode.Should().Be("NPR");
        card.OrganizerName.Should().Be("KTM Tech Circle");
        card.StartsAt.Local.Should().Be(new DateTimeOffset(2027, 3, 20, 18, 0, 0, new TimeSpan(5, 45, 0)));
        card.CoverImageUrl.Should().BeNull();
        typeof(EventCard).GetProperties().Select(p => p.Name).Should().NotContain(["JoinUrl", "Online", "OrganizerUserId", "Version"]);
    }

    // ---- Validation --------------------------------------------------------------------------------

    [Fact]
    public void Bad_filters_are_reported_by_query_parameter_name()
    {
        var act = () => new EventSearchCriteria(
            Text: new string('x', 101),
            CountryCode: "Nepal",
            From: new DateTimeOffset(2027, 3, 2, 0, 0, 0, TimeSpan.Zero),
            To: new DateTimeOffset(2027, 3, 1, 0, 0, 0, TimeSpan.Zero)).Normalize();

        act.Should().Throw<DomainException>().Which.Errors.Keys.Should().BeEquivalentTo("q", "country", "to");
    }

    [Fact]
    public void The_query_string_is_parsed_leniently_but_wrong_values_are_named()
    {
        new SearchEventsRequest { Mode = "online, HYBRID", Price = "Free", Available = true }.ToCriteria()
            .Should().Match<EventSearchCriteria>(c =>
                c.Modes!.SequenceEqual(new[] { EventMode.Online, EventMode.Hybrid }) && c.Price == PriceFilter.Free && c.AvailableOnly);

        var act = () => new SearchEventsRequest { Mode = "Online,Teleport", Price = "cheap", Country = "Nepal" }.ToCriteria();
        act.Should().Throw<DomainException>().Which.Errors.Keys.Should().BeEquivalentTo(["mode", "price", "country"], "every bad filter is reported at once");
    }

    [Theory]
    [InlineData("100%", "100\\%")]
    [InlineData("a_b", "a\\_b")]
    [InlineData("[x]", "\\[x]")]
    [InlineData("c:\\temp", "c:\\\\temp")]
    public void Like_patterns_treat_user_text_literally(string input, string escaped)
        => EventSearchQuery.EscapeLike(input).Should().Be(escaped);
}
