using EventFlow.Domain.Common;
using FluentAssertions;

namespace EventFlow.UnitTests.Catalog;

public class EventTimeTests
{
    private static readonly TimeZoneInfo Kathmandu = EventTime.FindZone("Asia/Kathmandu")!;
    private static readonly TimeZoneInfo NewYork = EventTime.FindZone("America/New_York")!;

    [Fact]
    public void Nepal_local_time_converts_with_the_plus_5_45_offset()
    {
        var (utc, error) = EventTime.ToUtc(new DateTime(2027, 3, 20, 18, 0, 0), Kathmandu);

        error.Should().BeNull();
        utc.Should().Be(new DateTimeOffset(2027, 3, 20, 12, 15, 0, TimeSpan.Zero));
        EventTime.ToLocal(utc!.Value, Kathmandu).Should().Be(new DateTimeOffset(2027, 3, 20, 18, 0, 0, new TimeSpan(5, 45, 0)));
    }

    [Theory]
    [InlineData("Asia/Kathmandu")]
    [InlineData("Europe/London")]
    [InlineData("UTC")]
    public void Iana_zones_are_found(string id) => EventTime.FindZone(id).Should().NotBeNull();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Mars/Olympus_Mons")]
    [InlineData("Asia/Kathmandu; DROP TABLE")]
    public void Unknown_zones_are_rejected(string? id) => EventTime.FindZone(id).Should().BeNull();

    [Fact]
    public void Times_with_their_own_offset_are_rejected_as_ambiguous()
    {
        EventTime.ToUtc(new DateTime(2027, 3, 20, 18, 0, 0, DateTimeKind.Utc), Kathmandu).Error.Should().Contain("without an offset");
        EventTime.ToUtc(new DateTime(2027, 3, 20, 18, 0, 0, DateTimeKind.Local), Kathmandu).Error.Should().NotBeNull();
    }

    [Fact]
    public void A_time_skipped_by_daylight_saving_is_rejected()
        => EventTime.ToUtc(new DateTime(2027, 3, 14, 2, 30, 0), NewYork).Error.Should().Contain("does not exist");

    [Fact]
    public void A_time_that_happens_twice_is_rejected()
        => EventTime.ToUtc(new DateTime(2027, 11, 7, 1, 30, 0), NewYork).Error.Should().Contain("happens twice");

    [Fact]
    public void Daylight_saving_offsets_are_applied_per_date()
    {
        EventTime.ToUtc(new DateTime(2027, 1, 15, 9, 0, 0), NewYork).Utc!.Value.Hour.Should().Be(14); // EST, UTC-5
        EventTime.ToUtc(new DateTime(2027, 7, 15, 9, 0, 0), NewYork).Utc!.Value.Hour.Should().Be(13); // EDT, UTC-4
    }
}
