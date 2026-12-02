using System.Text.Json;
using EventFlow.Application.Admin;
using EventFlow.Application.Payments;
using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Domain.Payments;
using EventFlow.Infrastructure.Email;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Payments;

public sealed class PaymentService : IPaymentService
{
    private static readonly PaymentStatus[] Open = [PaymentStatus.Initiated, PaymentStatus.Pending, PaymentStatus.VerificationFailed];

    private readonly AppDbContext _db;
    private readonly IPaymentProviderRegistry _providers;
    private readonly IPaymentProcessor _processor;
    private readonly IPlatformSettings _settings;
    private readonly TimeProvider _clock;
    private readonly AppUrlOptions _urls;
    private readonly ILogger<PaymentService> _logger;

    public PaymentService(
        AppDbContext db, IPaymentProviderRegistry providers, IPaymentProcessor processor, IPlatformSettings settings, TimeProvider clock,
        IOptions<AppUrlOptions> urls, ILogger<PaymentService> logger)
    {
        _db = db;
        _providers = providers;
        _processor = processor;
        _settings = settings;
        _clock = clock;
        _urls = urls.Value;
        _logger = logger;
    }

    public async Task<IReadOnlyList<PaymentMethodView>> MethodsAsync(CancellationToken cancellationToken)
    {
        // A provider an administrator paused (an outage, say) is not offered for new payments.
        var paused = (await _settings.CurrentAsync(cancellationToken)).PausedProviders;
        return _providers.Enabled.Where(p => !paused.Contains(p.Code))
            .Select(p => new PaymentMethodView(p.Code, p.Capabilities.DisplayName, p.Capabilities.IsSimulated)).ToList();
    }

    public async Task<PaymentView> StartAsync(
        Guid userId, Guid bookingId, string provider, string? idempotencyKey, CancellationToken cancellationToken)
    {
        var key = idempotencyKey?.Trim();
        if (string.IsNullOrEmpty(key) || key.Length is < Booking.IdempotencyKeyMinLength or > PaymentAttempt.IdempotencyKeyMaxLength)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "Send an idempotency key with the payment.", ErrorType.Validation,
                new Dictionary<string, string[]> { ["idempotencyKey"] = [$"Required: {Booking.IdempotencyKeyMinLength}-{PaymentAttempt.IdempotencyKeyMaxLength} characters, new for each click, reused when retrying it."] });
        }

        var booking = await _db.Bookings.AsNoTracking().SingleOrDefaultAsync(b => b.Id == bookingId && b.UserId == userId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "Booking not found.", ErrorType.NotFound);

        // A retried click finds its attempt, whatever has happened since.
        var replay = await _db.Payments.AsNoTracking().Include(p => p.Attempts)
            .Where(p => p.BookingId == bookingId && p.Attempts.Any(a => a.IdempotencyKey == key))
            .SingleOrDefaultAsync(cancellationToken);
        if (replay is not null)
        {
            return await ViewAsync(replay, replay.Attempts.Single(a => a.IdempotencyKey == key), cancellationToken);
        }

        var now = _clock.GetUtcNow();
        if (await _db.Events.AnyAsync(e => e.Id == booking.EventId && e.Status == EventStatus.Cancelled, cancellationToken))
        {
            // Its bookings are being cancelled and refunded; taking new money for it would only be refunded too.
            throw new DomainException(ErrorCodes.PaymentNotAllowed, "This event was cancelled, so it can no longer be paid for.", ErrorType.BusinessRule);
        }
        if (booking.Status != BookingStatus.PendingPayment || booking.ExpiresAtUtc <= now)
        {
            // Payment.Create gives the precise reason (free, expired, not waiting for payment).
            if (booking.Status == BookingStatus.PendingPayment)
            {
                throw new DomainException(ErrorCodes.PaymentNotAllowed, "The time to pay for this booking has run out.", ErrorType.BusinessRule);
            }
            Payment.Create(booking, provider, now);
        }
        var adapter = _providers.Get(provider);
        if ((await _settings.CurrentAsync(cancellationToken)).PausedProviders.Contains(adapter.Code))
        {
            // Only new payments: ones already started are still verified, called back and refunded.
            throw new DomainException(ErrorCodes.PaymentProviderUnavailable,
                $"{adapter.Capabilities.DisplayName} is not available right now. Choose another way to pay, or try again later.", ErrorType.BusinessRule);
        }
        if (!adapter.Capabilities.Currencies.Contains(booking.CurrencyCode))
        {
            throw new DomainException(ErrorCodes.PaymentProviderUnavailable, $"{adapter.Capabilities.DisplayName} does not take {booking.CurrencyCode}.", ErrorType.BusinessRule);
        }

        var (payment, attempt) = await OpenAttemptAsync(booking, adapter.Code, key, now, cancellationToken);
        if (attempt.HasRedirect)
        {
            return await ViewAsync(payment, attempt, cancellationToken);
        }

        var booker = await _db.Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => new PaymentCustomer(u.Name, u.Email!, u.PhoneNumber)).SingleAsync(cancellationToken);
        var title = await _db.Events.AsNoTracking().Where(e => e.Id == booking.EventId).Select(e => e.Title).SingleAsync(cancellationToken);
        PaymentInitiation started;
        try
        {
            started = await adapter.InitiateAsync(new InitiatePaymentRequest(
                payment.Id, payment.MerchantReference, payment.Amount, payment.CurrencyCode, booking.PublicBookingNumber,
                $"{title} ({booking.PublicBookingNumber})",
                PaymentLinks.BookingPage(_urls, booking.Id, payment.Id), PaymentLinks.BookingPage(_urls, booking.Id, payment.Id, cancelled: true),
                booker, attempt.AttemptNumber,
                PaymentLinks.GatewayReturn(_urls, adapter.Code, payment.MerchantReference, cancelled: false),
                PaymentLinks.GatewayReturn(_urls, adapter.Code, payment.MerchantReference, cancelled: true)), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not DomainException)
        {
            _logger.LogWarning(ex, "Provider {Provider} could not start payment {Reference}", adapter.Code, payment.MerchantReference);
            attempt.Complete(succeeded: false);
            await _db.SaveChangesAsync(cancellationToken);
            throw new DomainException(ErrorCodes.PaymentProviderUnavailable,
                $"{adapter.Capabilities.DisplayName} could not start the payment. Try again in a moment.", ErrorType.BusinessRule);
        }

        attempt.RecordRequest(payment.MerchantReference, started.ProviderReference);
        attempt.RecordRedirect(started.RedirectUrl.ToString(), started.HttpMethod,
            started.FormFields.Count == 0 ? null : JsonSerializer.Serialize(started.FormFields));
        payment.MarkPending(started.ProviderReference);
        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Payment {Reference} for booking {BookingNumber} started with {Provider} (attempt {Attempt})",
            payment.MerchantReference, booking.PublicBookingNumber, adapter.Code, attempt.AttemptNumber);
        return await ViewAsync(payment, attempt, cancellationToken);
    }

    public async Task<PaymentView> GetMineAsync(Guid userId, Guid paymentId, CancellationToken cancellationToken)
    {
        var payment = await LoadMineAsync(userId, paymentId, cancellationToken);
        return await ViewAsync(payment, null, cancellationToken);
    }

    public async Task<PaymentView> VerifyMineAsync(Guid userId, Guid paymentId, CancellationToken cancellationToken)
    {
        var payment = await LoadMineAsync(userId, paymentId, cancellationToken);
        if (PaymentStatusRules.IsOpen(payment.Status))
        {
            var outcome = await _providers.Get(payment.Provider).VerifyAsync(
                new VerifyPaymentRequest(payment.MerchantReference, payment.ProviderTransactionId, payment.Amount, payment.CurrencyCode, payment.Attempts.Count),
                cancellationToken);
            await _processor.ApplyAsync(payment.Id, outcome, cancellationToken);
            payment = await LoadMineAsync(userId, paymentId, cancellationToken);
        }
        return await ViewAsync(payment, null, cancellationToken);
    }

    /// <summary>
    /// The booking's open payment with this provider and a new attempt on it, saved, so the reference
    /// exists before the provider hears of it. An open payment with another provider is abandoned.
    /// </summary>
    private async Task<(Payment Payment, PaymentAttempt Attempt)> OpenAttemptAsync(
        Booking booking, string provider, string key, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await _db.Payments.AnyAsync(p => p.BookingId == booking.Id && PaymentStatusRules.MoneyReceivedStatuses.Contains(p.Status), cancellationToken))
        {
            throw new DomainException(ErrorCodes.PaymentNotAllowed, "This booking has already been paid.", ErrorType.Conflict);
        }

        var open = await _db.Payments.Include(p => p.Attempts)
            .SingleOrDefaultAsync(p => p.BookingId == booking.Id && Open.Contains(p.Status), cancellationToken);
        if (open is not null && open.Provider != provider)
        {
            open.Abandon($"The payer switched to {provider}.");
            await _db.SaveChangesAsync(cancellationToken);
            open = null;
        }

        var payment = open ?? Payment.Create(booking, provider, now);
        var attempt = payment.StartAttempt(key, now);
        if (open is null)
        {
            _db.Payments.Add(payment);
        }
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            return (payment, attempt);
        }
        catch (DbUpdateException)
        {
            // Another click for this booking got there first (one open payment per booking).
            _db.ChangeTracker.Clear();
            var winner = await _db.Payments.Include(p => p.Attempts)
                .SingleOrDefaultAsync(p => p.BookingId == booking.Id && p.Attempts.Any(a => a.IdempotencyKey == key), cancellationToken);
            return winner is not null
                ? (winner, winner.Attempts.Single(a => a.IdempotencyKey == key))
                : throw new DomainException(ErrorCodes.Conflict, "A payment for this booking is already starting. Try again in a moment.", ErrorType.Conflict);
        }
    }

    private async Task<Payment> LoadMineAsync(Guid userId, Guid paymentId, CancellationToken cancellationToken) =>
        await (from p in _db.Payments.AsNoTracking().Include(p => p.Attempts)
               join b in _db.Bookings on p.BookingId equals b.Id
               where p.Id == paymentId && b.UserId == userId
               select p).SingleOrDefaultAsync(cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "Payment not found.", ErrorType.NotFound);

    private async Task<PaymentView> ViewAsync(Payment payment, PaymentAttempt? attempt, CancellationToken cancellationToken)
    {
        var booking = await _db.Bookings.AsNoTracking().Where(b => b.Id == payment.BookingId)
            .Select(b => new { b.PublicBookingNumber, b.Status }).SingleAsync(cancellationToken);
        // While open, the latest attempt's destination is where the payer should (still) go.
        var current = attempt ?? (PaymentStatusRules.IsOpen(payment.Status) ? payment.Attempts.OrderBy(a => a.AttemptNumber).LastOrDefault() : null);
        var redirect = current is { RedirectUrl: { } url }
            ? new PaymentRedirectView(new Uri(url), current.RedirectMethod ?? "GET",
                current.RedirectFieldsJson is null ? new Dictionary<string, string>() : JsonSerializer.Deserialize<Dictionary<string, string>>(current.RedirectFieldsJson)!)
            : null;
        var simulated = _providers.Enabled.FirstOrDefault(p => p.Code == payment.Provider)?.Capabilities.IsSimulated
            ?? payment.Provider == SimulatedPaymentProvider.ProviderCode;
        return new PaymentView(
            payment.Id, payment.BookingId, booking.PublicBookingNumber, booking.Status, payment.Provider, simulated,
            payment.MerchantReference, payment.Status, payment.Amount, payment.CurrencyCode, payment.FailureMessage,
            payment.CreatedAtUtc, payment.VerifiedAtUtc, redirect);
    }
}
