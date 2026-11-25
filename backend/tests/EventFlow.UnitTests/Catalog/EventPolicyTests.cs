using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using FluentAssertions;

namespace EventFlow.UnitTests.Catalog;

public class EventPolicyTests
{
    private static readonly Guid EventId = Guid.NewGuid();
    private static readonly DateTimeOffset Start = new(2027, 3, 20, 12, 15, 0, TimeSpan.Zero);

    private static PolicyDetails Details(
        bool allowed = true, int? hours = 48, int refund = 80, bool organizerMayCancel = true, bool release = true, string? terms = null) =>
        new(allowed, hours, refund, organizerMayCancel, release, terms);

    [Fact]
    public void The_default_policy_allows_cancelling_until_24_hours_before_without_a_refund()
    {
        var policy = EventPolicy.CreateDefault(EventId);

        policy.Version.Should().Be(1);
        policy.CancellationDeadlineHours.Should().Be(24);
        policy.RefundPercent.Should().Be(0, "refunds are opt-in for organizers");
        policy.OrganizerMayCancelBookings.Should().BeTrue();
        policy.ReleaseInventoryOnCancellation.Should().BeTrue();
        policy.Describe().Should().Be("Cancellation allowed until 24 hours before the event starts, without a refund.");
    }

    [Fact]
    public void Changes_create_the_next_version_and_leave_the_old_one_untouched()
    {
        var v1 = EventPolicy.CreateDefault(EventId);

        var v2 = v1.Next(Details(terms: "  Bring your ticket.  "));

        v2.Version.Should().Be(2);
        v2.Id.Should().NotBe(v1.Id);
        v2.EventId.Should().Be(EventId);
        v2.RefundPercent.Should().Be(80);
        v2.Terms.Should().Be("Bring your ticket.");
        v1.RefundPercent.Should().Be(0, "earlier versions are never modified");
        v2.Next(Details()).Version.Should().Be(3);
    }

    [Fact]
    public void Settings_that_do_not_apply_are_cleared_when_cancellation_is_off()
    {
        var policy = EventPolicy.CreateDefault(EventId).Next(Details(allowed: false, hours: 72, refund: 50));

        policy.CancellationDeadlineHours.Should().BeNull();
        policy.RefundPercent.Should().Be(0);
        policy.Describe().Should().Be("Bookings cannot be cancelled by attendees.");
    }

    [Theory]
    [InlineData(null, 100, "cancellationDeadlineHours")]
    [InlineData(-1, 100, "cancellationDeadlineHours")]
    [InlineData(9000, 100, "cancellationDeadlineHours")]
    [InlineData(24, 101, "refundPercent")]
    [InlineData(24, -5, "refundPercent")]
    public void Invalid_settings_are_reported_per_field(int? hours, int refund, string field)
    {
        var act = () => EventPolicy.CreateDefault(EventId).Next(Details(hours: hours, refund: refund));

        act.Should().Throw<DomainException>().Which.Errors.Should().ContainKey(field);
    }

    [Fact]
    public void Terms_are_limited_in_length()
        => ((Action)(() => EventPolicy.CreateDefault(EventId).Next(Details(terms: new string('t', 5001)))))
            .Should().Throw<DomainException>().Which.Errors.Should().ContainKey("terms");

    [Fact]
    public void Attendees_may_cancel_up_to_and_including_the_deadline()
    {
        var policy = EventPolicy.CreateDefault(EventId); // 24 h before

        policy.CanAttendeeCancel(Start.AddHours(-24), Start).Should().BeTrue();
        policy.CanAttendeeCancel(Start.AddHours(-24).AddSeconds(1), Start).Should().BeFalse();
        policy.CanAttendeeCancel(Start.AddDays(-10), Start).Should().BeTrue();
    }

    [Fact]
    public void A_zero_hour_deadline_allows_cancelling_until_the_start()
    {
        var policy = EventPolicy.CreateDefault(EventId).Next(Details(hours: 0));

        policy.CanAttendeeCancel(Start, Start).Should().BeTrue();
        policy.CanAttendeeCancel(Start.AddSeconds(1), Start).Should().BeFalse();
    }

    [Fact]
    public void No_one_may_cancel_when_cancellation_is_off()
        => EventPolicy.CreateDefault(EventId).Next(Details(allowed: false)).CanAttendeeCancel(Start.AddDays(-30), Start).Should().BeFalse();

    [Theory]
    [InlineData(48, 100, "Free cancellation until 2 days before the event starts (full refund).")]
    [InlineData(36, 100, "Free cancellation until 36 hours before the event starts (full refund).")]
    [InlineData(1, 100, "Free cancellation until 1 hour before the event starts (full refund).")]
    [InlineData(0, 100, "Free cancellation until the event starts (full refund).")]
    [InlineData(168, 50, "Cancellation allowed until 7 days before the event starts, with a 50% refund.")]
    [InlineData(24, 0, "Cancellation allowed until 24 hours before the event starts, without a refund.")]
    public void The_summary_reads_naturally(int hours, int refund, string expected)
        => EventPolicy.CreateDefault(EventId).Next(Details(hours: hours, refund: refund)).Describe().Should().Be(expected);
}
