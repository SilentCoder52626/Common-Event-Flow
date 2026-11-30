using EventFlow.Infrastructure.Email;

namespace EventFlow.Infrastructure.Payments;

/// <summary>The public URLs a payment sends people to, in one place.</summary>
public static class PaymentLinks
{
    /// <summary>The booking page that shows a payment's verified state (and offers to retry).</summary>
    public static Uri BookingPage(AppUrlOptions urls, Guid bookingId, Guid paymentId, bool cancelled = false)
    {
        ArgumentNullException.ThrowIfNull(urls);
        return new Uri($"{urls.WebBaseUrl.TrimEnd('/')}/bookings/{bookingId}?payment={paymentId}{(cancelled ? "&cancelled=1" : string.Empty)}");
    }

    /// <summary>The bookings list, for a return about a payment that is not known.</summary>
    public static Uri Bookings(AppUrlOptions urls)
    {
        ArgumentNullException.ThrowIfNull(urls);
        return new Uri($"{urls.WebBaseUrl.TrimEnd('/')}/bookings");
    }

    /// <summary>
    /// The API's return endpoint (GET /api/v1/payments/return/{provider}/{reference}[/failed]). Path
    /// segments only, no query string: eSewa appends "?data=…" to whatever URL it is given.
    /// </summary>
    public static Uri GatewayReturn(AppUrlOptions urls, string provider, string merchantReference, bool cancelled)
    {
        ArgumentNullException.ThrowIfNull(urls);
        return new Uri($"{urls.PublicApiBase()}/v1/payments/return/{Uri.EscapeDataString(provider)}/{Uri.EscapeDataString(merchantReference)}{(cancelled ? "/failed" : string.Empty)}");
    }
}
