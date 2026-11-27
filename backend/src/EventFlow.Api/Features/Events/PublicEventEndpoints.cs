using EventFlow.Application.Catalog;
using EventFlow.Domain.Catalog;
using FastEndpoints;

namespace EventFlow.Api.Features.Events;

public sealed class GetPublicEventRequest
{
    public string Slug { get; set; } = string.Empty;
}

/// <summary>Public side of online access: the platform only; the join link comes with a booking.</summary>
public sealed record PublicOnlineAccessResponse(MeetingPlatform Platform, bool JoinDetailsSharedAfterBooking);

/// <summary>The attendee-facing rules of the event's current policy.</summary>
public sealed record PublicPolicyResponse(
    bool AttendeeCancellationAllowed,
    int? CancellationDeadlineHours,
    int RefundPercent,
    string? Terms,
    string Summary);

public sealed record PublicOrganizerRefResponse(Guid Id, string DisplayName, string? LogoUrl);

/// <summary>
/// The public event page. Must never gain private fields (join link, owner user id, version, audit
/// data): a unit test checks every property reachable from this type.
/// </summary>
public sealed record PublicEventResponse(
    Guid Id,
    string Slug,
    string Title,
    EventStatus Status,
    string? CancellationReason,
    string? Summary,
    string? Description,
    CategoryRefResponse Category,
    EventFormat Format,
    EventMode Mode,
    string TimeZoneId,
    EventInstantResponse StartsAt,
    EventInstantResponse EndsAt,
    EventInstantResponse? BookingOpensAt,
    EventInstantResponse? BookingClosesAt,
    int? Capacity,
    BookingModel BookingModel,
    VenueResponse? Venue,
    PublicOnlineAccessResponse? Online,
    MediaResponse? CoverImage,
    IReadOnlyList<MediaResponse> Gallery,
    PublicPolicyResponse? Policy,
    PublicOrganizerRefResponse? Organizer)
{
    public static PublicEventResponse From(PublicEventView v) => new(
        v.Id, v.Slug, v.Title, v.Status, v.CancellationReason, v.Summary, v.Description,
        new CategoryRefResponse(v.Category.Id, v.Category.Name, v.Category.Slug),
        v.Format, v.Mode, v.TimeZoneId,
        EventInstantResponse.From(v.StartsAt), EventInstantResponse.From(v.EndsAt),
        EventInstantResponse.FromOptional(v.BookingOpensAt), EventInstantResponse.FromOptional(v.BookingClosesAt),
        v.Capacity, v.BookingModel,
        VenueResponse.From(v.Venue),
        v.Online is { } o ? new PublicOnlineAccessResponse(o.Platform, o.JoinDetailsSharedAfterBooking) : null,
        MediaResponse.FromOptional(v.CoverImage),
        v.Gallery.Select(MediaResponse.From).ToList(),
        v.Policy is { } p ? new PublicPolicyResponse(p.AttendeeCancellationAllowed, p.CancellationDeadlineHours, p.RefundPercent, p.Terms, p.Summary) : null,
        v.Organizer is { } org ? new PublicOrganizerRefResponse(org.Id, org.DisplayName, org.LogoUrl) : null);
}

/// <summary>Public: an event's page by its slug.</summary>
public sealed class GetPublicEventEndpoint : Endpoint<GetPublicEventRequest, PublicEventResponse>
{
    private readonly IEventDiscoveryService _discovery;

    public GetPublicEventEndpoint(IEventDiscoveryService discovery) => _discovery = discovery;

    public override void Configure()
    {
        Get("/events/{slug}");
        Version(1);
        AllowAnonymous();
        Description(b => b
            .WithTags("Events")
            .Produces<PublicEventResponse>()
            .ProducesProblemDetails(StatusCodes.Status404NotFound));
        Summary(s =>
        {
            s.Summary = "Get an event's public page by its slug.";
            s.Description =
                "No sign-in needed. Times come in UTC and in the event's own time zone (timeZoneId). Cancelled events " +
                "stay visible with status Cancelled and the organizer's reason. Online join details are never " +
                "included. Ticket and slot stock is live, so it comes from GET /events/{id}/availability. Drafts and " +
                "unpublished events are 404.";
        });
    }

    public override async Task HandleAsync(GetPublicEventRequest req, CancellationToken ct) =>
        await Send.OkAsync(PublicEventResponse.From(await _discovery.GetBySlugAsync(req.Slug, ct)), ct);
}
