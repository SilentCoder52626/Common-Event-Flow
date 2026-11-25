using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common;
using EventFlow.Domain.Common.Errors;
using FluentAssertions;

namespace EventFlow.UnitTests.Catalog;

public class EventDraftTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 10, 0, 0, 0, TimeSpan.Zero);
    private static readonly Guid Organizer = Guid.NewGuid();

    internal static EventDraftDetails Valid(
        string? title = "Kathmandu Tech Meetup",
        DateTime? starts = null,
        DateTime? ends = null,
        DateTime? opens = null,
        DateTime? closes = null,
        int? capacity = 120,
        string? timeZoneId = "Asia/Kathmandu",
        BookingModel? bookingModel = BookingModel.TicketsOnly,
        SlotCapacityPolicy? slotPolicy = null,
        EventFormat? format = EventFormat.Community,
        EventMode? mode = EventMode.Physical,
        Guid? categoryId = null) =>
        new(title, "Monthly meetup for developers.", "Talks, demos and networking.", categoryId ?? Guid.NewGuid(),
            format, mode, timeZoneId, starts ?? new DateTime(2027, 3, 20, 18, 0, 0), ends ?? new DateTime(2027, 3, 20, 21, 0, 0),
            opens, closes, capacity, bookingModel, slotPolicy);

    private static Dictionary<string, string[]> ErrorsOf(EventDraftDetails details)
    {
        var act = () => Event.CreateDraft(Organizer, details, Now);
        var error = act.Should().Throw<DomainException>().Which;
        error.Code.Should().Be(ErrorCodes.ValidationFailed);
        return error.Errors.ToDictionary(e => e.Key, e => e.Value);
    }

    [Fact]
    public void A_valid_draft_stores_utc_times_with_the_zone()
    {
        var draft = Event.CreateDraft(Organizer, Valid(), Now);

        draft.Status.Should().Be(EventStatus.Draft);
        draft.OrganizerUserId.Should().Be(Organizer);
        draft.TimeZoneId.Should().Be("Asia/Kathmandu");
        draft.StartsAtUtc.Should().Be(new DateTimeOffset(2027, 3, 20, 12, 15, 0, TimeSpan.Zero));
        draft.EndsAtUtc.Should().Be(new DateTimeOffset(2027, 3, 20, 15, 15, 0, TimeSpan.Zero));
        draft.BookingOpensAtUtc.Should().BeNull("defaults to 'when published'");
        draft.BookingClosesAtUtc.Should().BeNull("defaults to 'when the event starts'");
        draft.SlotCapacityPolicy.Should().Be(SlotCapacityPolicy.SharedEventCapacity);
        draft.PublishedAtUtc.Should().BeNull();
    }

    [Fact]
    public void Slug_is_the_title_plus_a_random_suffix()
    {
        var a = Event.CreateDraft(Organizer, Valid(title: "Kathmandu Tech Meetup!"), Now);
        var b = Event.CreateDraft(Organizer, Valid(title: "Kathmandu Tech Meetup!"), Now);

        a.Slug.Should().MatchRegex("^kathmandu-tech-meetup-[a-z2-9]{6}$");
        a.Slug.Should().NotBe(b.Slug);
        Slug.IsValid(a.Slug, Event.SlugMaxLength).Should().BeTrue();
    }

    [Fact]
    public void Non_latin_titles_get_a_generic_slug()
        => Event.CreateDraft(Organizer, Valid(title: "काठमाडौं प्रविधि भेला"), Now).Slug.Should().MatchRegex("^event-[a-z2-9]{6}$");

    [Fact]
    public void Very_long_titles_still_give_a_slug_within_the_limit()
        => Event.CreateDraft(Organizer, Valid(title: string.Join(' ', Enumerable.Repeat("conference", 13))), Now)
            .Slug.Length.Should().BeLessOrEqualTo(Event.SlugMaxLength);

    [Fact]
    public void Every_missing_required_field_is_reported_together()
    {
        var errors = ErrorsOf(new EventDraftDetails(null, null, null, null, null, null, null, null, null, null, null, null, null, null));

        errors.Keys.Should().BeEquivalentTo(
            "title", "categoryId", "format", "mode", "bookingModel", "timeZoneId", "startsAtLocal", "endsAtLocal");
    }

    [Fact]
    public void Events_must_start_in_the_future()
        => ErrorsOf(Valid(starts: new DateTime(2027, 1, 9, 18, 0, 0), ends: new DateTime(2027, 1, 9, 20, 0, 0)))
            .Should().ContainKey("startsAtLocal");

    [Fact]
    public void Events_must_end_after_they_start()
        => ErrorsOf(Valid(ends: new DateTime(2027, 3, 20, 18, 0, 0))).Should().ContainKey("endsAtLocal");

    [Fact]
    public void Events_cannot_last_longer_than_sixty_days()
        => ErrorsOf(Valid(ends: new DateTime(2027, 5, 20, 18, 0, 0))).Should().ContainKey("endsAtLocal");

    [Fact]
    public void Booking_window_must_open_before_it_closes_and_close_before_the_end()
    {
        ErrorsOf(Valid(opens: new DateTime(2027, 3, 1, 9, 0, 0), closes: new DateTime(2027, 2, 1, 9, 0, 0)))
            .Should().ContainKey("bookingOpensAtLocal");
        ErrorsOf(Valid(closes: new DateTime(2027, 3, 20, 22, 0, 0))).Should().ContainKey("bookingClosesAtLocal");
    }

    [Fact]
    public void Booking_may_stay_open_until_the_event_ends()
        => Event.CreateDraft(Organizer, Valid(closes: new DateTime(2027, 3, 20, 21, 0, 0)), Now)
            .BookingClosesAtUtc.Should().Be(new DateTimeOffset(2027, 3, 20, 15, 15, 0, TimeSpan.Zero));

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(100_001)]
    public void Capacity_must_be_positive_and_bounded(int capacity)
        => ErrorsOf(Valid(capacity: capacity)).Should().ContainKey("capacity");

    [Fact]
    public void No_overall_capacity_is_allowed()
        => Event.CreateDraft(Organizer, Valid(capacity: null), Now).Capacity.Should().BeNull();

    [Fact]
    public void Undefined_enum_values_are_rejected()
        => ErrorsOf(Valid(format: (EventFormat)42, mode: (EventMode)42, bookingModel: (BookingModel)42, slotPolicy: (SlotCapacityPolicy)42))
            .Keys.Should().Contain(["format", "mode", "bookingModel", "slotCapacityPolicy"]);

    [Fact]
    public void Unknown_time_zones_are_rejected()
        => ErrorsOf(Valid(timeZoneId: "Nowhere/City")).Should().ContainKey("timeZoneId");

    [Fact]
    public void Times_sent_with_an_offset_are_rejected()
        => ErrorsOf(Valid(starts: new DateTime(2027, 3, 20, 18, 0, 0, DateTimeKind.Utc))).Should().ContainKey("startsAtLocal");

    [Fact]
    public void Title_length_is_enforced()
    {
        ErrorsOf(Valid(title: "ab")).Should().ContainKey("title");
        ErrorsOf(Valid(title: new string('t', 151))).Should().ContainKey("title");
    }
}
