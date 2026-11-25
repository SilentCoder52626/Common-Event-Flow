using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Domain.Catalog;

namespace EventFlow.Api.Features.Events;

/// <summary>
/// New draft. Dates are the organizer's wall-clock times in <see cref="TimeZoneId"/>, without an
/// offset (e.g. "2026-12-20T18:00"); the server converts them to UTC.
/// </summary>
public sealed class CreateEventRequest
{
    public string? Title { get; set; }
    public string? Summary { get; set; }
    public string? Description { get; set; }
    public Guid? CategoryId { get; set; }
    public EventFormat? Format { get; set; }
    public EventMode? Mode { get; set; }

    /// <summary>IANA time zone, e.g. "Asia/Kathmandu".</summary>
    public string? TimeZoneId { get; set; }

    public DateTime? StartsAtLocal { get; set; }
    public DateTime? EndsAtLocal { get; set; }

    /// <summary>Optional; when empty, booking opens as soon as the event is published.</summary>
    public DateTime? BookingOpensAtLocal { get; set; }

    /// <summary>Optional; when empty, booking closes when the event starts.</summary>
    public DateTime? BookingClosesAtLocal { get; set; }

    /// <summary>Optional overall attendee limit; ticket and slot limits apply in addition.</summary>
    public int? Capacity { get; set; }

    public BookingModel? BookingModel { get; set; }

    /// <summary>Optional; defaults to SharedEventCapacity.</summary>
    public SlotCapacityPolicy? SlotCapacityPolicy { get; set; }

    public EventDraftDetails ToDetails() => new(
        Title, Summary, Description, CategoryId, Format, Mode, TimeZoneId, StartsAtLocal, EndsAtLocal,
        BookingOpensAtLocal, BookingClosesAtLocal, Capacity, BookingModel, SlotCapacityPolicy);
}

public sealed record EventInstantResponse(DateTimeOffset Utc, DateTimeOffset Local)
{
    public static EventInstantResponse From(EventInstant i) => new(i.Utc, i.Local);

    public static EventInstantResponse? FromOptional(EventInstant? i) => i is null ? null : From(i);
}

public sealed record CategoryRefResponse(Guid Id, string Name, string Slug);

public sealed record OrganizerEventResponse(
    Guid Id,
    string Slug,
    string Title,
    string? Summary,
    string? Description,
    CategoryRefResponse Category,
    EventFormat Format,
    EventMode Mode,
    EventStatus Status,
    string TimeZoneId,
    EventInstantResponse StartsAt,
    EventInstantResponse EndsAt,
    EventInstantResponse? BookingOpensAt,
    EventInstantResponse? BookingClosesAt,
    int? Capacity,
    BookingModel BookingModel,
    SlotCapacityPolicy SlotCapacityPolicy,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    string Version)
{
    public static OrganizerEventResponse From(OrganizerEventView v) => new(
        v.Id, v.Slug, v.Title, v.Summary, v.Description,
        new CategoryRefResponse(v.Category.Id, v.Category.Name, v.Category.Slug),
        v.Format, v.Mode, v.Status, v.TimeZoneId,
        EventInstantResponse.From(v.StartsAt), EventInstantResponse.From(v.EndsAt),
        EventInstantResponse.FromOptional(v.BookingOpensAt), EventInstantResponse.FromOptional(v.BookingClosesAt),
        v.Capacity, v.BookingModel, v.SlotCapacityPolicy, v.CreatedAtUtc, v.UpdatedAtUtc, v.Version);
}

public sealed record OrganizerEventSummaryResponse(
    Guid Id,
    string Slug,
    string Title,
    EventStatus Status,
    EventMode Mode,
    string CategoryName,
    string TimeZoneId,
    EventInstantResponse StartsAt);

/// <summary>Standard page envelope for list endpoints.</summary>
public sealed record PageResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount, int TotalPages, bool HasNextPage);

public static class PageResponse
{
    public static PageResponse<T> From<TSource, T>(PagedResult<TSource> page, Func<TSource, T> map) =>
        new(page.Items.Select(map).ToList(), page.Page, page.PageSize, page.TotalCount, page.TotalPages, page.HasNextPage);
}
