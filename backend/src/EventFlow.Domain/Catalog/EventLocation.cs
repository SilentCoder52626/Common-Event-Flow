using System.Globalization;
using EventFlow.Domain.Organizers;

namespace EventFlow.Domain.Catalog;

/// <summary>Where a physical or hybrid event happens (FR-EVT-04). Every field is public.</summary>
public sealed class EventVenue
{
    public const int NameMaxLength = 150;
    public const int AddressMaxLength = 250;
    public const int CityMaxLength = 100;
    public const int RegionMaxLength = 100;
    public const int InstructionsMaxLength = 1000;

    private EventVenue()
    {
        // for EF Core
    }

    internal EventVenue(string venueName, string addressLine, string city, string? region, string countryCode,
        decimal? latitude, decimal? longitude, string? instructions)
    {
        VenueName = venueName;
        AddressLine = addressLine;
        City = city;
        Region = region;
        CountryCode = countryCode;
        Latitude = latitude;
        Longitude = longitude;
        Instructions = instructions;
    }

    public string VenueName { get; private set; } = string.Empty;

    public string AddressLine { get; private set; } = string.Empty;

    public string City { get; private set; } = string.Empty;

    /// <summary>Province or state, e.g. "Bagmati".</summary>
    public string? Region { get; private set; }

    /// <summary>ISO 3166-1 alpha-2, e.g. "NP".</summary>
    public string CountryCode { get; private set; } = string.Empty;

    public decimal? Latitude { get; private set; }

    public decimal? Longitude { get; private set; }

    /// <summary>Directions for attendees, e.g. "Enter through gate 2; parking behind the hall".</summary>
    public string? Instructions { get; private set; }
}

public enum MeetingPlatform
{
    Zoom,
    GoogleMeet,
    MicrosoftTeams,
    YouTubeLive,
    Other,
}

/// <summary>
/// How online attendees join (FR-EVT-05). <see cref="Platform"/> is public; <see cref="JoinUrl"/>
/// and <see cref="JoinInstructions"/> are private: only the organizer, and later attendees with a
/// confirmed booking, may see them. Public views have no field that could carry them.
/// </summary>
public sealed class EventOnlineAccess
{
    public const int JoinUrlMaxLength = 500;
    public const int JoinInstructionsMaxLength = 1000;

    private EventOnlineAccess()
    {
        // for EF Core
    }

    internal EventOnlineAccess(MeetingPlatform platform, string? joinUrl, string? joinInstructions)
    {
        Platform = platform;
        JoinUrl = joinUrl;
        JoinInstructions = joinInstructions;
    }

    public MeetingPlatform Platform { get; private set; }

    /// <summary>Private. May be added close to the event; required before publishing.</summary>
    public string? JoinUrl { get; private set; }

    /// <summary>Private, e.g. a passcode or dial-in number.</summary>
    public string? JoinInstructions { get; private set; }
}

/// <summary>Venue fields as entered.</summary>
public sealed record VenueDetails(
    string? VenueName,
    string? AddressLine,
    string? City,
    string? Region,
    string? CountryCode,
    decimal? Latitude,
    decimal? Longitude,
    string? Instructions);

/// <summary>Online access fields as entered.</summary>
public sealed record OnlineAccessDetails(MeetingPlatform? Platform, string? JoinUrl, string? JoinInstructions);

/// <summary>Validates and normalizes location input; errors use dotted field names, e.g. "venue.city".</summary>
public static class EventLocationRules
{
    public static (EventVenue? Venue, EventOnlineAccess? Online) Validate(
        EventMode? mode, VenueDetails? venue, OnlineAccessDetails? online, Action<string, string> fail)
    {
        ArgumentNullException.ThrowIfNull(fail);

        if (mode == EventMode.Physical && online is not null)
        {
            fail("online", "A physical event has no online access. Choose hybrid for both.");
        }
        if (mode == EventMode.Online && venue is not null)
        {
            fail("venue", "An online event has no venue. Choose hybrid for both.");
        }

        return (venue is null ? null : ValidateVenue(venue, fail), online is null ? null : ValidateOnline(online, fail));
    }

    /// <summary>What is still missing before the event can be published (checked again at publish).</summary>
    public static IReadOnlyList<string> MissingForPublish(EventMode mode, EventVenue? venue, EventOnlineAccess? online)
    {
        var missing = new List<string>();
        if (mode is EventMode.Physical or EventMode.Hybrid && venue is null)
        {
            missing.Add("Add the venue.");
        }
        if (mode is EventMode.Online or EventMode.Hybrid && online?.JoinUrl is null)
        {
            missing.Add("Add the online join link.");
        }
        return missing;
    }

    private static EventVenue? ValidateVenue(VenueDetails v, Action<string, string> fail)
    {
        var name = Required(v.VenueName, EventVenue.NameMaxLength, "venue.venueName", "Venue name", fail);
        var address = Required(v.AddressLine, EventVenue.AddressMaxLength, "venue.addressLine", "Address", fail);
        var city = Required(v.City, EventVenue.CityMaxLength, "venue.city", "City", fail);
        var region = Optional(v.Region, EventVenue.RegionMaxLength, "venue.region", "Region", fail);
        var instructions = Optional(v.Instructions, EventVenue.InstructionsMaxLength, "venue.instructions", "Instructions", fail);

        var country = v.CountryCode?.Trim().ToUpperInvariant();
        if (country is null || country.Length != 2 || !IsKnownCountry(country))
        {
            fail("venue.countryCode", "Use a two-letter country code, e.g. NP.");
        }

        if (v.Latitude.HasValue != v.Longitude.HasValue)
        {
            fail("venue.latitude", "Give both latitude and longitude, or neither.");
        }
        else if (v.Latitude is < -90 or > 90 || v.Longitude is < -180 or > 180)
        {
            fail("venue.latitude", "Coordinates are out of range.");
        }

        return name is null || address is null || city is null || country is null
            ? null
            : new EventVenue(name, address, city, region, country,
                v.Latitude is { } lat ? Math.Round(lat, 6) : null,
                v.Longitude is { } lng ? Math.Round(lng, 6) : null,
                instructions);
    }

    private static EventOnlineAccess? ValidateOnline(OnlineAccessDetails o, Action<string, string> fail)
    {
        if (o.Platform is null || !Enum.IsDefined(o.Platform.Value))
        {
            fail("online.platform", "Choose the meeting platform.");
        }

        var joinUrl = string.IsNullOrWhiteSpace(o.JoinUrl) ? null : o.JoinUrl.Trim();
        if (joinUrl is not null && (joinUrl.Length > EventOnlineAccess.JoinUrlMaxLength
            || !OrganizerProfileRules.IsWebUrl(joinUrl, requireHttps: true)))
        {
            fail("online.joinUrl", "The join link must be an https:// address.");
        }

        var instructions = Optional(o.JoinInstructions, EventOnlineAccess.JoinInstructionsMaxLength,
            "online.joinInstructions", "Join instructions", fail);

        return o.Platform is { } platform && Enum.IsDefined(platform)
            ? new EventOnlineAccess(platform, joinUrl, instructions)
            : null;
    }

    private static string? Required(string? value, int max, string field, string label, Action<string, string> fail)
    {
        var clean = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        if (clean is null)
        {
            fail(field, $"{label} is required.");
        }
        else if (clean.Length > max)
        {
            fail(field, $"{label} must be at most {max} characters.");
        }
        return clean;
    }

    private static string? Optional(string? value, int max, string field, string label, Action<string, string> fail)
    {
        var clean = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        if (clean?.Length > max)
        {
            fail(field, $"{label} must be at most {max} characters.");
        }
        return clean;
    }

    private static bool IsKnownCountry(string code)
    {
        try
        {
            return string.Equals(new RegionInfo(code).TwoLetterISORegionName, code, StringComparison.Ordinal);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
