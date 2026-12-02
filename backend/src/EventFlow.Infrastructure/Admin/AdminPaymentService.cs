using EventFlow.Application.Admin;
using EventFlow.Application.Common;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Payments;
using EventFlow.Infrastructure.Catalog;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EventFlow.Infrastructure.Admin;

public sealed class AdminPaymentService : IAdminPaymentService
{
    private static readonly PaymentStatus[] Open = [PaymentStatus.Initiated, PaymentStatus.Pending, PaymentStatus.VerificationFailed];
    private static readonly RefundStatus[] InFlight = [RefundStatus.Pending, RefundStatus.Processing];

    private readonly AppDbContext _db;
    private readonly TimeProvider _clock;

    public AdminPaymentService(AppDbContext db, TimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<PagedResult<AdminPaymentRow>> SearchAsync(AdminPaymentQuery query, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(page);

        var payments = _db.Payments.AsNoTracking();
        if (query.Status is { } status)
        {
            payments = payments.Where(p => p.Status == status);
        }
        if (query.Provider?.Trim().ToLowerInvariant() is { Length: > 0 } provider)
        {
            payments = payments.Where(p => p.Provider == provider);
        }
        if (query.Search?.Trim() is { Length: > 0 } text)
        {
            var term = text[..Math.Min(text.Length, 100)];
            var number = Booking.NormalizeNumber(term);
            var pattern = $"%{EventSearchQuery.EscapeLike(term)}%";
            payments = payments.Where(p =>
                p.MerchantReference == term
                || p.ProviderTransactionId == term
                || _db.Bookings.Any(b => b.Id == p.BookingId
                    && (b.PublicBookingNumber == number
                        || _db.Users.Any(u => u.Id == b.UserId && EF.Functions.Like(u.Email!, pattern, "\\")))));
        }

        var total = await payments.CountAsync(cancellationToken);
        var rows = await AdminPaymentRows.Query(_db, payments.OrderByDescending(p => p.InitiatedAtUtc).ThenBy(p => p.Id).Skip(page.Skip).Take(page.PageSize))
            .ToListAsync(cancellationToken);
        return new PagedResult<AdminPaymentRow>(rows, page.Page, page.PageSize, total);
    }

    public async Task<AdminPaymentDetail> GetAsync(Guid paymentId, CancellationToken cancellationToken)
    {
        var row = await AdminPaymentRows.Query(_db, _db.Payments.AsNoTracking().Where(p => p.Id == paymentId)).SingleOrDefaultAsync(cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "Payment not found.", ErrorType.NotFound);
        var attempts = await _db.PaymentAttempts.AsNoTracking().Where(a => a.PaymentId == paymentId).OrderBy(a => a.AttemptNumber)
            .Select(a => new AdminPaymentAttempt(a.AttemptNumber, a.Status, a.RequestReference, a.ProviderResponseReference, a.CreatedAtUtc))
            .ToListAsync(cancellationToken);
        var callbacks = await _db.PaymentCallbackLog.AsNoTracking().Where(c => c.PaymentId == paymentId).OrderBy(c => c.ReceivedAtUtc)
            .Select(c => new AdminPaymentCallback(c.ReceivedAtUtc, c.ProcessingStatus, c.ExternalEventId, c.FailureReason))
            .ToListAsync(cancellationToken);
        var refunds = await AdminPaymentRows.Refunds(_db.Refunds.AsNoTracking().Where(r => r.PaymentId == paymentId).OrderBy(r => r.RequestedAtUtc))
            .ToListAsync(cancellationToken);
        return new AdminPaymentDetail(row, attempts, callbacks, refunds);
    }

    public async Task<PaymentExceptions> ExceptionsAsync(CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var openSince = now - PaymentExceptions.UnsettledAfter;
        var slowSince = now - PaymentExceptions.SlowRefundAfter;
        var payments = _db.Payments.AsNoTracking();

        var needsDecision = await AdminPaymentRows.Query(_db,
                payments.Where(p => p.Status == PaymentStatus.ReconciliationRequired).OrderBy(p => p.InitiatedAtUtc).Take(PaymentExceptions.ListLimit))
            .ToListAsync(cancellationToken);
        var unsettled = await AdminPaymentRows.Query(_db,
                payments.Where(p => Open.Contains(p.Status) && p.InitiatedAtUtc < openSince).OrderBy(p => p.InitiatedAtUtc).Take(PaymentExceptions.ListLimit))
            .ToListAsync(cancellationToken);
        var failed = await AdminPaymentRows.Refunds(_db.Refunds.AsNoTracking()
                .Where(r => r.Status == RefundStatus.Failed
                    // Settled since by a later refund: no longer an exception.
                    && !_db.Refunds.Any(later => later.PaymentId == r.PaymentId && later.RequestedAtUtc > r.RequestedAtUtc && later.Status != RefundStatus.Failed))
                .OrderBy(r => r.RequestedAtUtc).Take(PaymentExceptions.ListLimit))
            .ToListAsync(cancellationToken);
        var slow = await AdminPaymentRows.Refunds(_db.Refunds.AsNoTracking()
                .Where(r => InFlight.Contains(r.Status) && r.RequestedAtUtc < slowSince)
                .OrderBy(r => r.RequestedAtUtc).Take(PaymentExceptions.ListLimit))
            .ToListAsync(cancellationToken);
        return new PaymentExceptions(needsDecision, unsettled, failed, slow, now);
    }
}

/// <summary>Projections shared by the payment and booking lookups.</summary>
internal static class AdminPaymentRows
{
    public static IQueryable<AdminPaymentRow> Query(AppDbContext db, IQueryable<Payment> payments) =>
        from p in payments
        join b in db.Bookings on p.BookingId equals b.Id
        join e in db.Events on b.EventId equals e.Id
        join u in db.Users on b.UserId equals u.Id into payers
        from u in payers.DefaultIfEmpty()
        select new AdminPaymentRow(
            p.Id, b.Id, b.PublicBookingNumber, b.Status, e.Title, u.Email ?? string.Empty, p.Provider, p.MerchantReference,
            p.ProviderTransactionId, p.Status, p.Amount, p.RefundedAmount, p.CurrencyCode, p.InitiatedAtUtc, p.VerifiedAtUtc,
            p.LastCheckedAtUtc, p.FailureCode, p.FailureMessage);

    public static IQueryable<AdminRefund> Refunds(IQueryable<Refund> refunds) =>
        refunds.Select(r => new AdminRefund(r.Id, r.PaymentId, r.BookingId, r.Amount, r.CurrencyCode, r.Reason, r.RequestedBy, r.Status,
            r.ProviderRefundReference, r.FailureMessage, r.RequestedAtUtc, r.CompletedAtUtc));
}
