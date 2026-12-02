using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Reporting;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Ticketing;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Reporting;

public sealed class AttendeeReportService : IAttendeeReportService
{
    /// <summary>The most rows one export carries; far beyond any single event's attendee list here.</summary>
    public const int MaxExportRows = 50_000;

    private static readonly BookingStatus[] Active = [BookingStatus.Confirmed, BookingStatus.PendingPayment, BookingStatus.PaymentReview];

    private readonly AppDbContext _db;
    private readonly IEventAccessGuard _access;
    private readonly IAuditTrail _audit;
    private readonly TimeProvider _clock;
    private readonly ILogger<AttendeeReportService> _logger;

    public AttendeeReportService(
        AppDbContext db, IEventAccessGuard access, IAuditTrail audit, TimeProvider clock, ILogger<AttendeeReportService> logger)
    {
        _db = db;
        _access = access;
        _audit = audit;
        _clock = clock;
        _logger = logger;
    }

    public async Task<AttendeeListPage> ListAsync(
        Guid ownerUserId, Guid eventId, AttendeeQuery query, PageRequest page, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(ownerUserId, eventId, EventOperation.ViewAttendees, cancellationToken);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(page);
        var zone = await ZoneAsync(eventId, cancellationToken);
        var rows = Rows(eventId, query);
        var total = await rows.CountAsync(cancellationToken);
        var items = await WithAnswersAsync(await rows.Skip(page.Skip).Take(page.PageSize).ToListAsync(cancellationToken), cancellationToken);
        return new AttendeeListPage(new PagedResult<AttendeeListItem>(items, page.Page, page.PageSize, total), zone);
    }

    public async Task<AttendeeExport> ExportCsvAsync(Guid ownerUserId, Guid eventId, AttendeeQuery query, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(ownerUserId, eventId, EventOperation.ViewAttendees, cancellationToken);
        ArgumentNullException.ThrowIfNull(query);
        var evt = await _db.Events.AsNoTracking().Where(e => e.Id == eventId).Select(e => new { e.Slug, e.TimeZoneId }).SingleAsync(cancellationToken);
        var items = await WithAnswersAsync(await Rows(eventId, query).Take(MaxExportRows).ToListAsync(cancellationToken), cancellationToken);

        var csv = AttendeeCsv.Write(items, await QuestionsAsync(eventId, items, cancellationToken), evt.TimeZoneId);
        var fileName = $"attendees-{evt.Slug}-{_clock.GetUtcNow():yyyyMMdd-HHmm}.csv";

        // FR-DASH-08 / FR-AUD: personal data leaving the platform is recorded, with what was asked for.
        _audit.Record(AuditActions.AttendeesExported, nameof(Event), eventId, null,
            new { Rows = items.Count, Scope = query.Scope.ToString(), Search = query.Search, query.CheckedIn, File = fileName });
        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("User {UserId} exported {Rows} attendees of event {EventId}", ownerUserId, items.Count, eventId);
        return new AttendeeExport(fileName, csv, items.Count);
    }

    private sealed record Row(
        Guid AttendeeId, string Name, string Email, string? Phone, string Admission, string? TicketCode, IssuedTicketStatus? TicketStatus,
        DateTimeOffset? CheckedInAtUtc, Guid BookingId, string BookingNumber, BookingStatus BookingStatus, string BookedByName,
        string BookedByEmail, DateTimeOffset BookedAtUtc);

    private IQueryable<Row> Rows(Guid eventId, AttendeeQuery query)
    {
        var rows = from a in _db.Attendees.AsNoTracking()
                   join b in _db.Bookings on a.BookingId equals b.Id
                   join i in _db.BookingItems on a.BookingItemId equals i.Id
                   join u in _db.Users on b.UserId equals u.Id
                   from t in _db.IssuedTickets.Where(t => t.AttendeeId == a.Id).DefaultIfEmpty()
                   where b.EventId == eventId
                   select new
                   {
                       a,
                       b,
                       i,
                       BookerName = u.Name,
                       BookerEmail = u.Email!,
                       Ticket = t,
                       CheckedInAt = t == null ? null : _db.CheckIns.Where(c => c.IssuedTicketId == t.Id && c.Status == CheckInStatus.Active)
                           .Select(c => (DateTimeOffset?)c.CheckedInAtUtc).FirstOrDefault(),
                   };

        rows = query.Scope switch
        {
            AttendeeScope.Confirmed => rows.Where(r => r.b.Status == BookingStatus.Confirmed),
            AttendeeScope.Active => rows.Where(r => Active.Contains(r.b.Status)),
            AttendeeScope.Cancelled => rows.Where(r => r.b.Status == BookingStatus.Cancelled),
            _ => rows,
        };
        if (query.CheckedIn is { } inside)
        {
            rows = inside ? rows.Where(r => r.CheckedInAt != null) : rows.Where(r => r.CheckedInAt == null);
        }
        var text = query.Search?.Trim();
        if (!string.IsNullOrEmpty(text))
        {
            var code = IssuedTicket.NormalizeCode(text);
            var number = Booking.NormalizeNumber(text);
            rows = rows.Where(r => r.a.FullName.Contains(text) || r.a.Email.Contains(text)
                || (code != null && r.Ticket != null && r.Ticket.PublicCode == code)
                || (number != null && r.b.PublicBookingNumber == number));
        }

        return rows
            .OrderBy(r => r.a.FullName).ThenBy(r => r.b.PublicBookingNumber).ThenBy(r => r.a.Position)
            .Select(r => new Row(
                r.a.Id, r.a.FullName, r.a.Email, r.a.Phone, r.i.DescriptionSnapshot,
                r.Ticket == null ? null : r.Ticket.PublicCode, r.Ticket == null ? null : r.Ticket.Status, r.CheckedInAt,
                r.b.Id, r.b.PublicBookingNumber, r.b.Status, r.BookerName, r.BookerEmail, r.b.CreatedAtUtc));
    }

    private async Task<IReadOnlyList<AttendeeListItem>> WithAnswersAsync(List<Row> rows, CancellationToken cancellationToken)
    {
        var ids = rows.Select(r => r.AttendeeId).ToList();
        var answers = (await _db.AttendeeAnswers.AsNoTracking().Where(x => ids.Contains(x.AttendeeId)).ToListAsync(cancellationToken))
            .ToLookup(x => x.AttendeeId);
        return rows.Select(r => new AttendeeListItem(
                r.AttendeeId, r.Name, r.Email, r.Phone, r.Admission, r.TicketCode, r.TicketStatus, r.CheckedInAtUtc, r.BookingId, r.BookingNumber,
                r.BookingStatus, r.BookedByName, r.BookedByEmail, r.BookedAtUtc,
                answers[r.AttendeeId].Select(x => new AttendeeAnswerItem(x.QuestionId, x.QuestionLabel, AttendeeCsv.Readable(x.Value))).ToList()))
            .ToList();
    }

    /// <summary>The CSV's question columns: the form's questions in its order (retired ones only if answered), then any others answered.</summary>
    private async Task<IReadOnlyList<(Guid Id, string Label)>> QuestionsAsync(Guid eventId, IReadOnlyList<AttendeeListItem> items, CancellationToken cancellationToken)
    {
        var answered = items.SelectMany(i => i.Answers).GroupBy(a => a.QuestionId).ToDictionary(g => g.Key, g => g.First().Question);
        var form = await (from f in _db.AttendeeForms.AsNoTracking()
                          join q in _db.AttendeeQuestions on f.Id equals q.FormId
                          where f.EventId == eventId && (!q.IsRetired || answered.Keys.Contains(q.Id))
                          orderby q.SortOrder
                          select new { q.Id, q.Label })
            .ToListAsync(cancellationToken);
        return form.Select(q => (q.Id, q.Label))
            .Concat(answered.Where(a => form.All(q => q.Id != a.Key)).OrderBy(a => a.Value, StringComparer.Ordinal).Select(a => (a.Key, a.Value)))
            .ToList();
    }

    private Task<string> ZoneAsync(Guid eventId, CancellationToken cancellationToken) =>
        _db.Events.AsNoTracking().Where(e => e.Id == eventId).Select(e => e.TimeZoneId).SingleAsync(cancellationToken);
}
