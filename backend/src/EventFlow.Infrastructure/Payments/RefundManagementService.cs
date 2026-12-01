using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Application.Payments;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Payments;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Payments;

public sealed class RefundManagementService : IRefundManagementService
{
    private readonly AppDbContext _db;
    private readonly IRefundService _refunds;
    private readonly IEventAccessGuard _access;
    private readonly IAuditTrail _audit;
    private readonly TimeProvider _clock;
    private readonly ILogger<RefundManagementService> _logger;

    public RefundManagementService(
        AppDbContext db, IRefundService refunds, IEventAccessGuard access, IAuditTrail audit, TimeProvider clock, ILogger<RefundManagementService> logger)
    {
        _db = db;
        _refunds = refunds;
        _access = access;
        _audit = audit;
        _clock = clock;
        _logger = logger;
    }

    public async Task<RefundView> RequestAsync(
        RefundRequester requester, Guid paymentId, decimal? amount, string reason, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requester);
        var why = reason?.Trim();
        if (string.IsNullOrEmpty(why) || why.Length > Refund.ReasonMaxLength)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "Give a reason for the refund.", ErrorType.Validation,
                new Dictionary<string, string[]> { ["reason"] = [$"Required, at most {Refund.ReasonMaxLength} characters."] });
        }

        var eventId = await EventOfAsync(paymentId, cancellationToken);
        if (!requester.AsAdministrator)
        {
            await _access.EnsureAsync(requester.UserId, eventId, EventOperation.ManageBookings, cancellationToken);
        }

        _db.ChangeTracker.Clear();
        var payment = await _db.Payments.SingleAsync(p => p.Id == paymentId, cancellationToken);
        if (payment.Status == PaymentStatus.ReconciliationRequired && !requester.AsAdministrator)
        {
            // The provider's facts disagree with ours; settling that is not the organizer's call (PRD §4.3).
            throw new DomainException(ErrorCodes.RefundNotAllowed,
                "This payment is waiting for reconciliation; an administrator will settle it.", ErrorType.Conflict);
        }

        var before = new { Status = payment.Status.ToString(), payment.RefundedAmount };
        var actor = requester.AsAdministrator ? BookingActor.Administrator : BookingActor.Organizer;
        var refund = payment.RequestRefund(amount ?? payment.Refundable, why, actor, _clock.GetUtcNow());
        _db.Refunds.Add(refund);
        _audit.Record(AuditActions.RefundRequested, nameof(Payment), payment.Id, before,
            new { Status = payment.Status.ToString(), RefundId = refund.Id, refund.Amount, refund.CurrencyCode, Reason = why, RequestedBy = actor.ToString() });
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Changed meanwhile (version check), or another refund started at the same moment (one in flight per payment).
            _db.ChangeTracker.Clear();
            throw new DomainException(ErrorCodes.StaleVersion,
                "This payment was just updated (for example, another refund started). Reload it and try again.", ErrorType.Conflict);
        }

        _logger.LogInformation("{Actor} {UserId} requested a refund of {Amount} {Currency} on payment {Reference}",
            actor, requester.UserId, refund.Amount, refund.CurrencyCode, payment.MerchantReference);
        await _refunds.SendAsync(refund.Id, cancellationToken); // never throws for provider trouble; retried later if needed
        return RefundView.From(await _db.Refunds.AsNoTracking().SingleAsync(r => r.Id == refund.Id, cancellationToken));
    }

    public async Task<IReadOnlyList<RefundView>> ListAsync(RefundRequester requester, Guid paymentId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requester);
        var owner = await (from p in _db.Payments
                           join b in _db.Bookings on p.BookingId equals b.Id
                           where p.Id == paymentId
                           select new { b.UserId, b.EventId })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw NotFound();
        if (!requester.AsAdministrator && owner.UserId != requester.UserId)
        {
            await _access.EnsureAsync(requester.UserId, owner.EventId, EventOperation.ViewFinancials, cancellationToken);
        }

        var refunds = await _db.Refunds.AsNoTracking().Where(r => r.PaymentId == paymentId)
            .OrderByDescending(r => r.RequestedAtUtc).ToListAsync(cancellationToken);
        return refunds.Select(RefundView.From).ToList();
    }

    public async Task<PagedResult<EventPaymentView>> ListEventPaymentsAsync(
        Guid ownerUserId, Guid eventId, PageRequest page, CancellationToken cancellationToken)
    {
        await _access.EnsureAsync(ownerUserId, eventId, EventOperation.ViewFinancials, cancellationToken);
        ArgumentNullException.ThrowIfNull(page);

        var query = from p in _db.Payments.AsNoTracking()
                    join b in _db.Bookings on p.BookingId equals b.Id
                    join u in _db.Users on b.UserId equals u.Id
                    where b.EventId == eventId
                    select new { Payment = p, b.PublicBookingNumber, BookingStatus = b.Status, u.Name };
        var total = await query.CountAsync(cancellationToken);
        var rows = await query.OrderByDescending(r => r.Payment.CreatedAtUtc).ThenBy(r => r.Payment.Id)
            .Skip(page.Skip).Take(page.PageSize).ToListAsync(cancellationToken);

        var items = rows.Select(r => new EventPaymentView(
            r.Payment.Id, r.Payment.BookingId, r.PublicBookingNumber, r.BookingStatus, r.Name, r.Payment.Provider, r.Payment.MerchantReference,
            r.Payment.Status, r.Payment.Amount, r.Payment.RefundedAmount, r.Payment.Refundable, r.Payment.CurrencyCode,
            r.Payment.CreatedAtUtc, r.Payment.VerifiedAtUtc)).ToList();
        return new PagedResult<EventPaymentView>(items, page.Page, page.PageSize, total);
    }

    private async Task<Guid> EventOfAsync(Guid paymentId, CancellationToken cancellationToken) =>
        await (from p in _db.Payments
               join b in _db.Bookings on p.BookingId equals b.Id
               where p.Id == paymentId
               select (Guid?)b.EventId)
            .SingleOrDefaultAsync(cancellationToken)
        ?? throw NotFound();

    private static DomainException NotFound() => new(ErrorCodes.NotFound, "Payment not found.", ErrorType.NotFound);
}
