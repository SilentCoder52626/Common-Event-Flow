using EventFlow.Application.Payments;
using EventFlow.Domain.Payments;
using EventFlow.Infrastructure.Email;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EventFlow.Infrastructure.Payments;

public sealed class PaymentCallbackHandler : IPaymentCallbackHandler
{
    private static readonly CallbackProcessingStatus[] Handled = [CallbackProcessingStatus.Processed, CallbackProcessingStatus.Duplicate];

    private readonly AppDbContext _db;
    private readonly IPaymentProviderRegistry _providers;
    private readonly IPaymentProcessor _processor;
    private readonly TimeProvider _clock;
    private readonly AppUrlOptions _urls;
    private readonly ILogger<PaymentCallbackHandler> _logger;

    public PaymentCallbackHandler(
        AppDbContext db, IPaymentProviderRegistry providers, IPaymentProcessor processor, TimeProvider clock,
        IOptions<AppUrlOptions> urls, ILogger<PaymentCallbackHandler> logger)
    {
        _db = db;
        _providers = providers;
        _processor = processor;
        _clock = clock;
        _urls = urls.Value;
        _logger = logger;
    }

    public async Task<Uri> HandleReturnAsync(
        string provider, string merchantReference, bool cancelled, ProviderCallback callback, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(callback);
        var code = provider?.Trim().ToLowerInvariant() ?? string.Empty;
        var reference = merchantReference?.Trim() ?? string.Empty;
        var payment = reference.Length is 0 or > Payment.ReferenceLength
            ? null
            : await _db.Payments.AsNoTracking()
                .Where(p => p.Provider == code && p.MerchantReference == reference)
                .Select(p => new { p.Id, p.BookingId })
                .SingleOrDefaultAsync(cancellationToken);

        if (callback.Query.Count > 0 || callback.Form.Count > 0 || !string.IsNullOrEmpty(callback.Body))
        {
            try
            {
                // Rejections are logged there; the payer still goes back to their booking, which shows the verified state.
                await HandleAsync(code, callback, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "A {Provider} return for payment {Reference} could not be processed", code, reference);
            }
        }
        return payment is null ? PaymentLinks.Bookings(_urls) : PaymentLinks.BookingPage(_urls, payment.BookingId, payment.Id, cancelled);
    }

    public async Task<CallbackHandling> HandleAsync(string provider, ProviderCallback callback, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(callback);
        var adapter = _providers.Get(provider); // PAYMENT_PROVIDER_UNAVAILABLE for unknown or switched-off providers
        var log = PaymentCallbackLog.Receive(adapter.Code, callback.RawForHashing(), null, _clock.GetUtcNow());

        // Replay of something already handled: nothing more to do, and the provider is not asked again.
        var replayOf = await _db.PaymentCallbackLog.AsNoTracking()
            .Where(c => c.Provider == log.Provider && c.PayloadHash == log.PayloadHash && Handled.Contains(c.ProcessingStatus))
            .Select(c => c.PaymentId)
            .FirstOrDefaultAsync(cancellationToken);
        if (replayOf is not null)
        {
            return await FinishAsync(log, l => l.Duplicate(replayOf), CallbackProcessingStatus.Duplicate, "Already handled.", cancellationToken);
        }
        _db.PaymentCallbackLog.Add(log);
        await _db.SaveChangesAsync(cancellationToken);

        try
        {
            var parsed = await adapter.ParseCallbackAsync(callback, cancellationToken);
            log.Identify(parsed.ExternalEventId);
            if (!parsed.Authentic)
            {
                _logger.LogWarning("Rejected {Provider} callback: {Reason}", adapter.Code, parsed.RejectionReason);
                return await FinishAsync(log, l => l.Rejected(parsed.RejectionReason ?? "Not authentic."), CallbackProcessingStatus.Rejected,
                    "Callback rejected.", cancellationToken);
            }

            var payment = await _db.Payments.AsNoTracking()
                .Where(p => p.Provider == adapter.Code
                    && ((parsed.MerchantReference != null && p.MerchantReference == parsed.MerchantReference)
                        || (parsed.ProviderReference != null && p.ProviderTransactionId == parsed.ProviderReference)))
                .Select(p => new { p.Id, p.MerchantReference, p.ProviderTransactionId, p.Amount, p.CurrencyCode, Attempts = p.Attempts.Count })
                .FirstOrDefaultAsync(cancellationToken);
            if (payment is null)
            {
                _logger.LogWarning("{Provider} callback for unknown payment {Reference}", adapter.Code, parsed.MerchantReference ?? parsed.ProviderReference);
                return await FinishAsync(log, l => l.Rejected("No such payment."), CallbackProcessingStatus.Rejected, "Unknown payment.", cancellationToken);
            }

            if (parsed.ExternalEventId is { } eventId && await _db.PaymentCallbackLog.AnyAsync(
                c => c.Provider == log.Provider && c.ExternalEventId == eventId && c.Id != log.Id && Handled.Contains(c.ProcessingStatus), cancellationToken))
            {
                return await FinishAsync(log, l => l.Duplicate(payment.Id), CallbackProcessingStatus.Duplicate, "Already handled.", cancellationToken);
            }

            // Never trust the callback's own claims: ask the provider (FR-PAY-06).
            var outcome = await adapter.VerifyAsync(
                new VerifyPaymentRequest(payment.MerchantReference, payment.ProviderTransactionId ?? parsed.ProviderReference, payment.Amount, payment.CurrencyCode, payment.Attempts),
                cancellationToken);
            var update = await _processor.ApplyAsync(payment.Id, outcome, cancellationToken);

            return update.Changed
                ? await FinishAsync(log, l => l.Processed(payment.Id), CallbackProcessingStatus.Processed, $"Payment is {update.To}.", cancellationToken)
                : await FinishAsync(log, l => l.Duplicate(payment.Id), CallbackProcessingStatus.Duplicate, "No change.", cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Handling a {Provider} callback failed; the provider may retry", adapter.Code);
            _db.ChangeTracker.Clear();
            log.Failed(ex.Message);
            _db.PaymentCallbackLog.Update(log);
            await _db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
    }

    /// <summary>Records how the callback ended (adding the row first for replays, which were not saved yet).</summary>
    private async Task<CallbackHandling> FinishAsync(
        PaymentCallbackLog log, Action<PaymentCallbackLog> mark, CallbackProcessingStatus status, string message, CancellationToken cancellationToken)
    {
        _db.ChangeTracker.Clear();
        var saved = await _db.PaymentCallbackLog.AnyAsync(c => c.Id == log.Id, cancellationToken);
        mark(log);
        if (saved)
        {
            // Every field may have changed since it was saved (status, provider event id, payment), so save them all.
            _db.PaymentCallbackLog.Update(log);
        }
        else
        {
            _db.PaymentCallbackLog.Add(log);
        }
        await _db.SaveChangesAsync(cancellationToken);
        return new CallbackHandling(status, message);
    }
}
