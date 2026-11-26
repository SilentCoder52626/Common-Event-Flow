using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using FluentAssertions;

namespace EventFlow.UnitTests.Catalog;

public class EventStatusTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 10, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset AfterEnd = new(2027, 3, 21, 0, 0, 0, TimeSpan.Zero); // event: 20 Mar 2027
    private const string Reason = "The venue flooded and is closed for repairs.";

    /// <summary>The lifecycle as specified (FR-EVT-15), written independently of the implementation.</summary>
    private static readonly HashSet<(EventStatus From, EventStatus To)> Expected =
    [
        (EventStatus.Draft, EventStatus.Published),
        (EventStatus.Draft, EventStatus.Cancelled),
        (EventStatus.Published, EventStatus.Unpublished),
        (EventStatus.Published, EventStatus.Cancelled),
        (EventStatus.Published, EventStatus.Completed),
        (EventStatus.Unpublished, EventStatus.Published),
        (EventStatus.Unpublished, EventStatus.Cancelled),
        (EventStatus.Unpublished, EventStatus.Completed),
    ];

    public static TheoryData<EventStatus, EventStatus> AllPairs()
    {
        var data = new TheoryData<EventStatus, EventStatus>();
        foreach (var from in Enum.GetValues<EventStatus>())
        {
            foreach (var to in Enum.GetValues<EventStatus>())
            {
                data.Add(from, to);
            }
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(AllPairs))]
    public void Transition_table_matches_the_specification(EventStatus from, EventStatus to)
        => EventStatusRules.CanMove(from, to).Should().Be(Expected.Contains((from, to)), $"{from} -> {to}");

    [Theory]
    [InlineData(EventStatus.Cancelled)]
    [InlineData(EventStatus.Completed)]
    public void Cancelled_and_completed_are_final(EventStatus status)
    {
        EventStatusRules.IsFinal(status).Should().BeTrue();
        EventStatusRules.NextStatuses(status).Should().BeEmpty();
    }

    // ---- Operations from every status ---------------------------------------------------------

    private static Event Ready() => Event.CreateDraft(
        Guid.NewGuid(), EventDraftTests.Valid() with { Venue = EventLocationTests.Venue() }, Now);

    internal static Event In(EventStatus status)
    {
        var e = Ready();
        switch (status)
        {
            case EventStatus.Published:
                e.Publish(Now, EventFlow.UnitTests.Inventory.PublishTestData.Ready(e));
                break;
            case EventStatus.Unpublished:
                e.Publish(Now, EventFlow.UnitTests.Inventory.PublishTestData.Ready(e));
                e.Unpublish();
                break;
            case EventStatus.Cancelled:
                e.Cancel(Reason, Now);
                break;
            case EventStatus.Completed:
                e.Publish(Now, EventFlow.UnitTests.Inventory.PublishTestData.Ready(e));
                e.Complete(AfterEnd);
                break;
        }
        e.Status.Should().Be(status);
        return e;
    }

    public enum Operation { Publish, Unpublish, Cancel, Complete }

    private static void Run(Event e, Operation op)
    {
        switch (op)
        {
            case Operation.Publish: e.Publish(Now, EventFlow.UnitTests.Inventory.PublishTestData.Ready(e)); break;
            case Operation.Unpublish: e.Unpublish(); break;
            case Operation.Cancel: e.Cancel(Reason, Now); break;
            case Operation.Complete: e.Complete(AfterEnd); break;
        }
    }

    private static EventStatus Target(Operation op) => op switch
    {
        Operation.Publish => EventStatus.Published,
        Operation.Unpublish => EventStatus.Unpublished,
        Operation.Cancel => EventStatus.Cancelled,
        _ => EventStatus.Completed,
    };

    public static TheoryData<EventStatus, Operation> EveryStatusAndOperation()
    {
        var data = new TheoryData<EventStatus, Operation>();
        foreach (var status in Enum.GetValues<EventStatus>())
        {
            foreach (var op in Enum.GetValues<Operation>())
            {
                data.Add(status, op);
            }
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(EveryStatusAndOperation))]
    public void Each_operation_succeeds_exactly_when_the_specification_allows_it(EventStatus from, Operation op)
    {
        var e = In(from);
        var act = () => Run(e, op);

        if (Expected.Contains((from, Target(op))))
        {
            act.Should().NotThrow();
            e.Status.Should().Be(Target(op));
        }
        else
        {
            var error = act.Should().Throw<DomainException>().Which;
            error.Code.Should().Be(ErrorCodes.InvalidStatusTransition);
            error.Type.Should().Be(ErrorType.Conflict);
            e.Status.Should().Be(from, "a refused transition changes nothing");
        }
    }

    // ---- Publishing --------------------------------------------------------------------------

    [Fact]
    public void Publishing_reports_every_blocker_together()
    {
        var e = Event.CreateDraft(Guid.NewGuid(), EventDraftTests.Valid(), Now); // physical, no venue

        var act = () => e.Publish(Now, EventFlow.UnitTests.Inventory.PublishTestData.Ready(e, organizerHasProfile: false, categoryIsActive: false));

        var error = act.Should().Throw<DomainException>().Which;
        error.Code.Should().Be(ErrorCodes.EventNotPublishable);
        error.Type.Should().Be(ErrorType.BusinessRule);
        error.Errors["publish"].Should().HaveCount(3)
            .And.Contain(m => m.Contains("venue")).And.Contain(m => m.Contains("organizer profile")).And.Contain(m => m.Contains("category"));
        e.Status.Should().Be(EventStatus.Draft);
    }

    [Fact]
    public void Events_that_have_started_cannot_be_published()
        => Ready().PublishBlockers(new DateTimeOffset(2027, 3, 20, 13, 0, 0, TimeSpan.Zero), EventFlow.UnitTests.Inventory.PublishTestData.Ready(Ready()))
            .Should().ContainSingle(m => m.Contains("already started"));

    [Fact]
    public void Events_whose_booking_window_closed_cannot_be_published()
    {
        var e = Event.CreateDraft(Guid.NewGuid(),
            EventDraftTests.Valid(closes: new DateTime(2027, 2, 1, 9, 0, 0)) with { Venue = EventLocationTests.Venue() }, Now);

        e.PublishBlockers(new DateTimeOffset(2027, 2, 2, 0, 0, 0, TimeSpan.Zero), EventFlow.UnitTests.Inventory.PublishTestData.Ready(e))
            .Should().ContainSingle(m => m.Contains("booking window"));
    }

    [Fact]
    public void First_publish_time_is_kept_through_unpublish_and_republish()
    {
        var e = Ready();
        e.Publish(Now, EventFlow.UnitTests.Inventory.PublishTestData.Ready(e));
        e.Unpublish();

        e.Publish(Now.AddDays(3), EventFlow.UnitTests.Inventory.PublishTestData.Ready(e));

        e.PublishedAtUtc.Should().Be(Now);
    }

    // ---- Cancel and complete ------------------------------------------------------------------

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("Too short")]
    public void Cancelling_needs_a_meaningful_reason(string? reason)
    {
        var e = Ready();

        var error = ((Action)(() => e.Cancel(reason, Now))).Should().Throw<DomainException>().Which;

        error.Errors.Should().ContainKey("reason");
        e.Status.Should().Be(EventStatus.Draft);
    }

    [Fact]
    public void Cancelling_records_when_and_why()
    {
        var e = In(EventStatus.Published);

        e.Cancel("  " + Reason + "  ", Now.AddDays(1));

        e.CancelledAtUtc.Should().Be(Now.AddDays(1));
        e.CancellationReason.Should().Be(Reason);
    }

    [Fact]
    public void An_event_cannot_be_completed_before_it_ends()
    {
        var e = In(EventStatus.Published);

        var error = ((Action)(() => e.Complete(new DateTimeOffset(2027, 3, 20, 14, 0, 0, TimeSpan.Zero)))).Should().Throw<DomainException>().Which;

        error.Message.Should().Contain("after it has ended");
        e.Status.Should().Be(EventStatus.Published);
    }

    [Theory]
    [InlineData(EventStatus.Cancelled)]
    [InlineData(EventStatus.Completed)]
    public void Final_events_cannot_be_edited(EventStatus status)
    {
        var e = In(status);

        ((Action)(() => e.SetLocation(EventMode.Online, null, EventLocationTests.Online())))
            .Should().Throw<DomainException>().Which.Code.Should().Be(ErrorCodes.EventNotEditable);
    }
}
