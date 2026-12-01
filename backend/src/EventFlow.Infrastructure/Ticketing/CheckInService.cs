using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Ticketing;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Payments;
using EventFlow.Domain.Ticketing;
using EventFlow.Infrastructure.Inventory;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Ticketing;

public sealed class CheckInService : ICheckInService
{
    private static readonly Dictionary<CheckInOutcome, string> Messages = new()
    {
        [CheckInOutcome.Admit] = "Checked in.",
        [CheckInOutcome.NotFound] = "No ticket matches this code.",
        [CheckInOutcome.WrongEvent] = "This ticket is for a different event.",
        [CheckInOutcome.EventCancelled] = "This event was cancelled.",
        [CheckInOutcome.TicketVoid] = "This ticket was cancelled.",
        [CheckInOutcome.Refunded] = "This ticket's payment was refunded.",
        [CheckInOutcome.AlreadyCheckedIn] = "Already checked in.",
        [CheckInOutcome.TooEarly] = "Check-in opens 24 hours before the event starts.",
        [CheckInOutcome.EventOver] = "Check-in has closed for this event.",
    };

    private readonly AppDbContext _db;
    private readonly IEventAccessGuard _access;
    private readonly IInventoryCounterStore _transactions;
    private readonly IAuditTrail _audit;
    private readonly TimeProvider _clock;
    private readonly ILogger<CheckInService> _logger;

    public CheckInService(
        AppDbContext db, IEventAccessGuard access, IInventoryCounterStore transactions, IAuditTrail audit, TimeProvider clock,
        ILogger<CheckInService> logger)
    {
        _db = db;
        _access = access;
        _transactions = transactions;
        _audit = audit;
        _clock = clock;
        _logger = logger;
    }

    public async Task<CheckInResult> ValidateAsync(Guid operatorUserId, Guid eventId, CheckInInput input, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(operatorUserId, eventId, EventOperation.CheckIn, cancellationToken);
        var (lookup, _) = Parse(input);
        var scan = await ResolveAsync(eventId, lookup, cancellationToken);
        var outcome = CheckInRules.Evaluate(scan.Subject, _clock.GetUtcNow());
        var message = outcome == CheckInOutcome.Admit ? "Valid ticket: ready to check in." : Messages[outcome];
        return Result(outcome, message, scan, scan.Active);
    }

    public async Task<CheckInResult> CheckInAsync(Guid operatorUserId, Guid eventId, CheckInInput input, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(operatorUserId, eventId, EventOperation.CheckIn, cancellationToken);
        var (lookup, method) = Parse(input);

        var first = await ResolveAsync(eventId, lookup, cancellationToken);
        if (first.Subject.Ticket is not { } found || found.EventId != eventId)
        {
            var refused = CheckInRules.Evaluate(first.Subject, _clock.GetUtcNow());
            _logger.LogInformation("Check-in at event {EventId} refused: {Outcome} ({Method})", eventId, refused, method);
            return Result(refused, Messages[refused], first, null);
        }

        // Scanners at several doors may read the same ticket at once: they take turns on it, so the
        // second sees the first's check-in instead of adding another.
        var (outcome, scan) = await _transactions.InTransactionAsync(async ct =>
        {
            _db.ChangeTracker.Clear();
            await _transactions.LockAsync($"check-in:{found.Id:N}", ct);
            var current = await ResolveAsync(eventId, lookup, ct);
            var now = _clock.GetUtcNow();
            var verdict = CheckInRules.Evaluate(current.Subject, now);
            if (verdict == CheckInOutcome.Admit)
            {
                var checkIn = new CheckIn(current.Subject.Ticket!, operatorUserId, method, now);
                _db.CheckIns.Add(checkIn);
                if (method == CheckInMethod.Manual)
                {
                    // FR-CHK-10: admitting without a scan is worth a trace.
                    _audit.Record(AuditActions.TicketCheckedInManually, nameof(IssuedTicket), found.Id, null,
                        new { CheckInId = checkIn.Id, Code = found.PublicCode });
                }
                await _db.SaveChangesAsync(ct);
            }
            return (verdict, current);
        }, cancellationToken);
        _db.ChangeTracker.Clear();

        var shown = outcome == CheckInOutcome.Admit ? (await ResolveAsync(eventId, lookup, cancellationToken)) : scan;
        _logger.LogInformation("Check-in of ticket {Code} at event {EventId}: {Outcome} ({Method})", found.PublicCode, eventId, outcome, method);
        return Result(outcome, Messages[outcome], shown, shown.Active);
    }

    public async Task<CheckInView> ReverseAsync(Guid operatorUserId, Guid eventId, Guid checkInId, string reason, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(operatorUserId, eventId, EventOperation.CheckIn, cancellationToken);
        var checkIn = await _db.CheckIns.SingleOrDefaultAsync(c => c.Id == checkInId && c.EventId == eventId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "Check-in not found.", ErrorType.NotFound);

        checkIn.Reverse(operatorUserId, reason, _clock.GetUtcNow());
        _audit.Record(AuditActions.CheckInReversed, nameof(IssuedTicket), checkIn.IssuedTicketId,
            new { CheckInId = checkIn.Id, Status = CheckInStatus.Active.ToString() },
            new { CheckInId = checkIn.Id, Status = checkIn.Status.ToString(), Reason = checkIn.CorrectionReason });
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new DomainException(ErrorCodes.StaleVersion, "This check-in was just changed. Reload and try again.", ErrorType.Conflict);
        }
        _logger.LogInformation("Check-in {CheckInId} at event {EventId} undone by {UserId}", checkIn.Id, eventId, operatorUserId);
        return (await Views(_db.CheckIns.Where(c => c.Id == checkIn.Id)).SingleAsync(cancellationToken));
    }

    public async Task<PagedResult<CheckInView>> ListAsync(Guid operatorUserId, Guid eventId, PageRequest page, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(operatorUserId, eventId, EventOperation.CheckIn, cancellationToken);
        ArgumentNullException.ThrowIfNull(page);
        var query = _db.CheckIns.Where(c => c.EventId == eventId);
        var total = await query.CountAsync(cancellationToken);
        var items = await Views(query.OrderByDescending(c => c.CheckedInAtUtc).ThenBy(c => c.Id).Skip(page.Skip).Take(page.PageSize))
            .ToListAsync(cancellationToken);
        return new PagedResult<CheckInView>(items, page.Page, page.PageSize, total);
    }

    public const int SearchLimit = 20;

    public async Task<IReadOnlyList<CheckInCandidate>> SearchAsync(Guid operatorUserId, Guid eventId, string query, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(operatorUserId, eventId, EventOperation.CheckIn, cancellationToken);
        var text = query?.Trim() ?? string.Empty;
        if (text.Length is < 2 or > 100)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "Search with 2 to 100 characters.", ErrorType.Validation,
                new Dictionary<string, string[]> { ["q"] = ["2 to 100 characters: a name, email, ticket code or booking number."] });
        }

        var code = IssuedTicket.NormalizeCode(text);
        var bookingNumber = BookingNumber(text);
        var rows = await (from t in _db.IssuedTickets.AsNoTracking()
                          join b in _db.Bookings on t.BookingId equals b.Id
                          join a in _db.Attendees on t.AttendeeId equals a.Id
                          join i in _db.BookingItems on t.BookingItemId equals i.Id
                          where t.EventId == eventId
                              && (a.FullName.Contains(text) || a.Email.Contains(text)
                                  || (code != null && t.PublicCode == code)
                                  || (bookingNumber != null && b.PublicBookingNumber == bookingNumber))
                          orderby t.Status, a.FullName, t.PublicCode
                          select new
                          {
                              t.Id,
                              t.PublicCode,
                              a.FullName,
                              a.Email,
                              i.DescriptionSnapshot,
                              b.PublicBookingNumber,
                              t.Status,
                              CheckedInAt = _db.CheckIns.Where(c => c.IssuedTicketId == t.Id && c.Status == CheckInStatus.Active)
                                  .Select(c => (DateTimeOffset?)c.CheckedInAtUtc).FirstOrDefault(),
                          })
            .Take(SearchLimit)
            .ToListAsync(cancellationToken);
        return rows.Select(r => new CheckInCandidate(
            r.Id, r.PublicCode, r.FullName, r.Email, r.DescriptionSnapshot, r.PublicBookingNumber, r.Status, r.CheckedInAt)).ToList();
    }

    /// <summary>"ef 7k3m 9qx2" → "EF-7K3M-9QX2"; null if it cannot be a booking number.</summary>
    private static string? BookingNumber(string text)
    {
        var chars = text.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray();
        return chars.Length == 10 && chars[0] == 'E' && chars[1] == 'F'
            ? $"EF-{new string(chars[2..6])}-{new string(chars[6..])}"
            : null;
    }

    public async Task<CheckInSummary> SummaryAsync(Guid operatorUserId, Guid eventId, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(operatorUserId, eventId, EventOperation.CheckIn, cancellationToken);
        var valid = await _db.IssuedTickets.CountAsync(t => t.EventId == eventId && t.Status == IssuedTicketStatus.Valid, cancellationToken);
        var inside = await _db.CheckIns.CountAsync(c => c.EventId == eventId && c.Status == CheckInStatus.Active, cancellationToken);
        return new CheckInSummary(valid, inside);
    }

    // ---- Looking a ticket up --------------------------------------------------------------------------

    private abstract record Lookup;

    private sealed record ByToken(byte[] Hash) : Lookup;

    private sealed record ByCode(string Code) : Lookup;

    private sealed record Unreadable : Lookup;

    /// <summary>Exactly one of a scanned QR text or a typed code.</summary>
    private static (Lookup Lookup, CheckInMethod Method) Parse(CheckInInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var qr = string.IsNullOrWhiteSpace(input.Qr) ? null : input.Qr;
        var code = string.IsNullOrWhiteSpace(input.Code) ? null : input.Code;
        if ((qr is null) == (code is null) || (qr?.Length ?? code!.Length) > 200)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "Send the scanned QR code or a ticket code.", ErrorType.Validation,
                new Dictionary<string, string[]> { ["qr"] = ["Exactly one of qr and code, up to 200 characters."] });
        }
        if (qr is not null)
        {
            return (TicketQr.TryReadToken(qr, out var token) ? new ByToken(TicketTokens.Hash(token)) : new Unreadable(), CheckInMethod.QrScan);
        }
        return (IssuedTicket.NormalizeCode(code) is { } normalized ? new ByCode(normalized) : new Unreadable(), CheckInMethod.Manual);
    }

    private sealed record Scan(CheckInSubject Subject, CheckInTicketView? Ticket, CheckInView? Active);

    private async Task<Scan> ResolveAsync(Guid eventId, Lookup lookup, CancellationToken cancellationToken)
    {
        var evt = await _db.Events.AsNoTracking().Where(e => e.Id == eventId)
            .Select(e => new { e.Status, e.StartsAtUtc, e.EndsAtUtc }).SingleAsync(cancellationToken);
        var tickets = _db.IssuedTickets.AsNoTracking();
        var ticket = lookup switch
        {
            ByToken t => await tickets.SingleOrDefaultAsync(x => x.TokenHash == t.Hash, cancellationToken),
            ByCode c => await tickets.SingleOrDefaultAsync(x => x.PublicCode == c.Code, cancellationToken),
            _ => null,
        };
        if (ticket is null || ticket.EventId != eventId)
        {
            // Nothing about another event's ticket is shown here.
            return new Scan(new CheckInSubject(eventId, ticket, null, null, evt.Status, evt.StartsAtUtc, evt.EndsAtUtc, null), null, null);
        }

        var details = await (from b in _db.Bookings
                             join a in _db.Attendees on ticket.AttendeeId equals a.Id
                             join i in _db.BookingItems on ticket.BookingItemId equals i.Id
                             where b.Id == ticket.BookingId
                             select new { b.Status, b.PublicBookingNumber, a.FullName, i.DescriptionSnapshot })
            .SingleAsync(cancellationToken);
        var payment = await _db.Payments.AsNoTracking()
            .Where(p => p.BookingId == ticket.BookingId && PaymentStatusRules.MoneyReceivedStatuses.Contains(p.Status))
            .Select(p => (PaymentStatus?)p.Status)
            .FirstOrDefaultAsync(cancellationToken);
        var activeEntity = await _db.CheckIns.AsNoTracking()
            .SingleOrDefaultAsync(c => c.IssuedTicketId == ticket.Id && c.Status == CheckInStatus.Active, cancellationToken);
        var active = activeEntity is null ? null : await Views(_db.CheckIns.Where(c => c.Id == activeEntity.Id)).SingleAsync(cancellationToken);

        return new Scan(
            new CheckInSubject(eventId, ticket, details.Status, payment, evt.Status, evt.StartsAtUtc, evt.EndsAtUtc, activeEntity),
            new CheckInTicketView(ticket.Id, ticket.PublicCode, details.FullName, details.DescriptionSnapshot, details.PublicBookingNumber),
            active);
    }

    private IQueryable<CheckInView> Views(IQueryable<CheckIn> checkIns) =>
        from c in checkIns.AsNoTracking()
        join t in _db.IssuedTickets on c.IssuedTicketId equals t.Id
        join a in _db.Attendees on t.AttendeeId equals a.Id
        join i in _db.BookingItems on t.BookingItemId equals i.Id
        join u in _db.Users on c.CheckedInByUserId equals u.Id
        select new CheckInView(c.Id, t.Id, t.PublicCode, a.FullName, i.DescriptionSnapshot, c.CheckedInAtUtc, u.Name, c.Method, c.Status,
            c.ReversedAtUtc, c.CorrectionReason);

    private static CheckInResult Result(CheckInOutcome outcome, string message, Scan scan, CheckInView? checkIn) =>
        new(outcome, outcome == CheckInOutcome.Admit, message, scan.Ticket, outcome is CheckInOutcome.Admit or CheckInOutcome.AlreadyCheckedIn ? checkIn : null);
}
