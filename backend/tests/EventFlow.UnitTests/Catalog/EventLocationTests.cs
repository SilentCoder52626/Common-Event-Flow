using System.Reflection;
using System.Text.Json;
using EventFlow.Application.Catalog;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using FluentAssertions;

namespace EventFlow.UnitTests.Catalog;

public class EventLocationTests
{
    private const string SecretLink = "https://zoom.us/j/9988776655?pwd=TopSecretPass";
    private const string SecretPasscode = "Passcode 445566";
    private static readonly DateTimeOffset Now = new(2027, 1, 10, 0, 0, 0, TimeSpan.Zero);

    internal static VenueDetails Venue(string? country = "NP", decimal? lat = 27.7172m, decimal? lng = 85.3240m) =>
        new("Hotel Annapurna", "Durbar Marg", "Kathmandu", "Bagmati", country, lat, lng, "Enter from the Durbar Marg gate.");

    internal static OnlineAccessDetails Online(string? joinUrl = SecretLink) =>
        new(MeetingPlatform.Zoom, joinUrl, SecretPasscode);

    private static Event Draft(EventMode mode, VenueDetails? venue = null, OnlineAccessDetails? online = null) =>
        Event.CreateDraft(Guid.NewGuid(), EventDraftTests.Valid(mode: mode) with { Venue = venue, Online = online }, Now);

    private static Dictionary<string, string[]> ErrorsOf(Func<object> act)
    {
        var error = act.Should().Throw<DomainException>().Which;
        error.Code.Should().Be(ErrorCodes.ValidationFailed);
        return error.Errors.ToDictionary(e => e.Key, e => e.Value);
    }

    private static EventCategory Category() => EventCategory.Create(new CategoryDetails("Technology", null, null, 1, true));

    // ---- Mode consistency --------------------------------------------------------------------

    [Fact]
    public void Hybrid_events_carry_both_venue_and_online_access()
    {
        var e = Draft(EventMode.Hybrid, Venue(), Online());

        e.Venue!.City.Should().Be("Kathmandu");
        e.Online!.JoinUrl.Should().Be(SecretLink);
        e.MissingForPublish().Should().BeEmpty();
    }

    [Fact]
    public void Physical_events_cannot_have_online_access_and_online_events_cannot_have_a_venue()
    {
        ErrorsOf(() => Draft(EventMode.Physical, Venue(), Online())).Should().ContainKey("online");
        ErrorsOf(() => Draft(EventMode.Online, Venue(), Online())).Should().ContainKey("venue");
    }

    [Theory]
    [InlineData(EventMode.Physical, "Add the venue.")]
    [InlineData(EventMode.Online, "Add the online join link.")]
    public void Missing_location_is_allowed_in_a_draft_but_blocks_publishing(EventMode mode, string expected)
        => Draft(mode).MissingForPublish().Should().Equal(expected);

    [Fact]
    public void An_online_event_without_its_link_yet_still_cannot_be_published()
        => Draft(EventMode.Online, online: Online(joinUrl: null)).MissingForPublish().Should().Equal("Add the online join link.");

    // ---- Venue -------------------------------------------------------------------------------

    [Fact]
    public void Venue_requires_name_address_city_and_country()
        => ErrorsOf(() => Draft(EventMode.Physical, new VenueDetails(" ", null, "", null, null, null, null, null)))
            .Keys.Should().BeEquivalentTo("venue.venueName", "venue.addressLine", "venue.city", "venue.countryCode");

    [Theory]
    [InlineData("np", "NP")]
    [InlineData(" IN ", "IN")]
    public void Country_codes_are_normalized(string input, string expected)
        => Draft(EventMode.Physical, Venue(country: input)).Venue!.CountryCode.Should().Be(expected);

    [Theory]
    [InlineData("XX")]
    [InlineData("NPL")]
    [InlineData("Nepal")]
    public void Unknown_country_codes_are_rejected(string code)
        => ErrorsOf(() => Draft(EventMode.Physical, Venue(country: code))).Should().ContainKey("venue.countryCode");

    [Fact]
    public void Coordinates_come_in_pairs_within_range_and_are_rounded()
    {
        ErrorsOf(() => Draft(EventMode.Physical, Venue(lng: null))).Should().ContainKey("venue.latitude");
        ErrorsOf(() => Draft(EventMode.Physical, Venue(lat: 95m))).Should().ContainKey("venue.latitude");

        var e = Draft(EventMode.Physical, Venue(lat: 27.71721234567m, lng: 85.32401234567m));
        e.Venue!.Latitude.Should().Be(27.717212m);
        e.Venue.Longitude.Should().Be(85.324012m);
        Draft(EventMode.Physical, Venue(lat: null, lng: null)).Venue!.Latitude.Should().BeNull();
    }

    // ---- Online access -----------------------------------------------------------------------

    [Theory]
    [InlineData("http://zoom.us/j/123")]
    [InlineData("javascript:alert(1)")]
    [InlineData("zoom.us/j/123")]
    [InlineData("https://user:pass@meet.example.com/x")]
    public void Join_links_must_be_plain_https(string url)
        => ErrorsOf(() => Draft(EventMode.Online, online: Online(joinUrl: url))).Should().ContainKey("online.joinUrl");

    [Fact]
    public void Online_access_needs_a_platform()
        => ErrorsOf(() => Draft(EventMode.Online, online: new OnlineAccessDetails(null, SecretLink, null)))
            .Should().ContainKey("online.platform");

    // ---- Changing location ---------------------------------------------------------------------

    [Fact]
    public void Set_location_replaces_mode_venue_and_online_together()
    {
        var e = Draft(EventMode.Physical, Venue());

        e.SetLocation(EventMode.Online, null, Online());

        e.Mode.Should().Be(EventMode.Online);
        e.Venue.Should().BeNull();
        e.Online!.Platform.Should().Be(MeetingPlatform.Zoom);
    }

    [Fact]
    public void Invalid_location_changes_leave_the_event_untouched()
    {
        var e = Draft(EventMode.Physical, Venue());

        ErrorsOf(() => { e.SetLocation(EventMode.Physical, null, Online()); return e; }).Should().ContainKey("online");

        e.Mode.Should().Be(EventMode.Physical);
        e.Venue.Should().NotBeNull();
    }

    // ---- The public view never carries private join details ---------------------------------

    [Fact]
    public void The_public_view_contains_no_join_link_or_passcode_once_serialized()
    {
        var e = Draft(EventMode.Hybrid, Venue(), Online());

        var json = JsonSerializer.Serialize(EventMappings.ToPublicView(e, Category()));

        json.Should().NotContain("zoom.us/j").And.NotContain("TopSecretPass").And.NotContain("445566");
        json.Should().Contain("Hotel Annapurna").And.Contain("\"JoinDetailsSharedAfterBooking\":true");
    }

    [Fact]
    public void The_organizer_view_does_include_the_join_details()
    {
        var view = EventMappings.ToOrganizerView(Draft(EventMode.Online, online: Online()), Category());

        view.Online!.JoinUrl.Should().Be(SecretLink);
        view.Online.JoinInstructions.Should().Be(SecretPasscode);
    }

    [Fact]
    public void No_type_reachable_from_the_public_view_can_hold_private_fields()
    {
        var forbidden = new[] { "JoinUrl", "JoinInstructions", "OrganizerUserId", "CreatedByUserId", "UpdatedByUserId", "RowVersion", "Version" };

        PropertyNamesReachableFrom(typeof(PublicEventView)).Should().NotContain(forbidden);
    }

    internal static HashSet<string> PropertyNamesReachableFrom(Type root)
    {
        var names = new HashSet<string>();
        var seen = new HashSet<Type>();
        var pending = new Stack<Type>([root]);
        while (pending.Count > 0)
        {
            var type = pending.Pop();
            if (!seen.Add(type) || type.Namespace?.StartsWith("EventFlow", StringComparison.Ordinal) != true)
            {
                continue;
            }
            foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                names.Add(p.Name);
                var t = Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType;
                pending.Push(t.IsGenericType ? t.GetGenericArguments()[0] : t);
            }
        }
        return names;
    }
}
