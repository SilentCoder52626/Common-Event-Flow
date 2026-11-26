using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using FluentAssertions;

namespace EventFlow.UnitTests.Catalog;

public class EventEditTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 10, 0, 0, 0, TimeSpan.Zero);

    private static Event Draft() => Event.CreateDraft(
        Guid.NewGuid(), EventDraftTests.Valid() with { Venue = EventLocationTests.Venue() }, Now);

    private static Event Published()
    {
        var e = Draft();
        e.Publish(Now, EventFlow.UnitTests.Inventory.PublishTestData.Ready(e));
        return e;
    }

    /// <summary>The event's current details, as an editor would resubmit them.</summary>
    private static EventDraftDetails Current(Event e) => EventDraftTests.Valid(categoryId: e.CategoryId);

    private static DomainException Fails(Action act) => act.Should().Throw<DomainException>().Which;

    [Fact]
    public void A_draft_can_change_everything()
    {
        var e = Draft();

        e.UpdateDetails(Current(e) with
        {
            Title = "Kathmandu AI Summit",
            TimeZoneId = "Asia/Kolkata",
            BookingModel = BookingModel.TicketsAndSlots,
            SlotCapacityPolicy = SlotCapacityPolicy.IndependentSessions,
            Capacity = 300,
        }, Now).Should().BeFalse("drafts have no attendees to notify");

        e.Title.Should().Be("Kathmandu AI Summit");
        e.TimeZoneId.Should().Be("Asia/Kolkata");
        e.StartsAtUtc.Should().Be(new DateTimeOffset(2027, 3, 20, 12, 30, 0, TimeSpan.Zero), "18:00 in India is UTC+5:30");
        e.BookingModel.Should().Be(BookingModel.TicketsAndSlots);
        e.Capacity.Should().Be(300);
    }

    [Fact]
    public void The_slug_never_changes_with_the_title()
    {
        var e = Draft();
        var slug = e.Slug;

        e.UpdateDetails(Current(e) with { Title = "A Completely Different Title" }, Now);

        e.Slug.Should().Be(slug, "shared links must keep working");
    }

    [Fact]
    public void Location_is_not_touched_by_a_details_update()
    {
        var e = Draft();

        e.UpdateDetails(Current(e) with { Mode = EventMode.Online, Venue = null }, Now);

        e.Mode.Should().Be(EventMode.Physical);
        e.Venue.Should().NotBeNull();
    }

    [Theory]
    [InlineData("bookingModel")]
    [InlineData("slotCapacityPolicy")]
    [InlineData("timeZoneId")]
    public void Booking_structure_and_time_zone_are_locked_after_publishing(string field)
    {
        var e = Published();
        var change = field switch
        {
            "bookingModel" => Current(e) with { BookingModel = BookingModel.SlotsOnly },
            "slotCapacityPolicy" => Current(e) with { SlotCapacityPolicy = SlotCapacityPolicy.IndependentSessions },
            _ => Current(e) with { TimeZoneId = "Asia/Kolkata" },
        };

        var error = Fails(() => e.UpdateDetails(change, Now));

        error.Code.Should().Be(ErrorCodes.EventFieldLocked);
        error.Errors.Keys.Should().Equal(field);
        Event.FieldsLockedAfterPublish.Should().Contain(field);
    }

    [Fact]
    public void Locks_still_apply_after_unpublishing()
    {
        var e = Published();
        e.Unpublish();

        Fails(() => e.UpdateDetails(Current(e) with { BookingModel = BookingModel.SlotsOnly }, Now))
            .Code.Should().Be(ErrorCodes.EventFieldLocked);
    }

    [Fact]
    public void A_published_event_can_still_change_its_texts_and_reports_schedule_changes()
    {
        var e = Published();

        e.UpdateDetails(Current(e) with { Title = "Kathmandu Tech Meetup (new talks)" }, Now).Should().BeFalse();
        e.UpdateDetails(Current(e) with { StartsAtLocal = new DateTime(2027, 3, 20, 17, 0, 0) }, Now)
            .Should().BeTrue("attendees must be told about a new start time");
    }

    [Fact]
    public void A_running_event_can_fix_its_description_without_touching_dates()
    {
        var e = Published();
        var duringTheEvent = new DateTimeOffset(2027, 3, 20, 13, 0, 0, TimeSpan.Zero);

        var act = () => e.UpdateDetails(Current(e) with { Description = "Slides are now online." }, duringTheEvent);

        act.Should().NotThrow("an unchanged start date does not need to be in the future");
        e.Description.Should().Be("Slides are now online.");
    }

    [Fact]
    public void Moving_the_start_into_the_past_is_refused()
        => Fails(() => Draft().UpdateDetails(
                Current(Draft()) with { StartsAtLocal = new DateTime(2027, 1, 5, 9, 0, 0), EndsAtLocal = new DateTime(2027, 1, 5, 10, 0, 0) }, Now))
            .Errors.Should().ContainKey("startsAtLocal");

    [Fact]
    public void Invalid_edits_change_nothing()
    {
        var e = Draft();

        Fails(() => e.UpdateDetails(Current(e) with { Title = "x", Capacity = 0 }, Now));

        e.Title.Should().Be("Kathmandu Tech Meetup");
        e.Capacity.Should().Be(120);
    }

    [Fact]
    public void Final_events_cannot_be_edited()
    {
        var e = Draft();
        e.Cancel("Cancelled because of the weather warning.", Now);

        Fails(() => e.UpdateDetails(Current(e), Now)).Code.Should().Be(ErrorCodes.EventNotEditable);
    }
}
