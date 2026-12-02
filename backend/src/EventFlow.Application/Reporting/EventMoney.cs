using EventFlow.Domain.Common;

namespace EventFlow.Application.Reporting;

/// <summary>A payment that brought money in: its amount, what has been refunded of it, and its booking's platform fee.</summary>
public sealed record ReceivedPayment(string CurrencyCode, decimal Amount, decimal Refunded, decimal BookingFee);

/// <summary>
/// How an event's money adds up, per currency (FR-DASH-04/09). The platform keeps its fee only on
/// what the event keeps: a payment refunded by half leaves half its booking's fee, a full refund none.
/// </summary>
public static class EventMoney
{
    public static IReadOnlyList<MoneySummary> Summarize(
        IEnumerable<(string CurrencyCode, decimal Value)> confirmedBookingValues,
        IEnumerable<ReceivedPayment> payments,
        IEnumerable<(string CurrencyCode, decimal Amount)> refundsInProgress)
    {
        ArgumentNullException.ThrowIfNull(confirmedBookingValues);
        ArgumentNullException.ThrowIfNull(payments);
        ArgumentNullException.ThrowIfNull(refundsInProgress);
        var values = confirmedBookingValues.ToList();
        var paid = payments.ToList();
        var pending = refundsInProgress.ToList();

        return values.Select(v => v.CurrencyCode).Concat(paid.Select(p => p.CurrencyCode)).Concat(pending.Select(r => r.CurrencyCode))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(c => c, StringComparer.Ordinal)
            .Select(currency =>
            {
                var mine = paid.Where(p => p.CurrencyCode == currency).ToList();
                var received = mine.Sum(p => p.Amount);
                var refunded = mine.Sum(p => p.Refunded);
                var fees = mine.Sum(p => KeptFee(p));
                return new MoneySummary(
                    currency,
                    values.Where(v => v.CurrencyCode == currency).Sum(v => v.Value),
                    received,
                    mine.Count,
                    refunded,
                    pending.Where(r => r.CurrencyCode == currency).Sum(r => r.Amount),
                    fees,
                    received - refunded - fees);
            })
            .ToList();
    }

    /// <summary>The fee on the part of a payment that was kept, rounded to the currency's smallest unit.</summary>
    private static decimal KeptFee(ReceivedPayment p)
    {
        if (p.Amount <= 0 || p.BookingFee <= 0)
        {
            return 0;
        }
        var kept = p.BookingFee * (1 - (Math.Min(p.Refunded, p.Amount) / p.Amount));
        return Currencies.IsKnown(p.CurrencyCode) ? Currencies.Round(kept, p.CurrencyCode) : Math.Round(kept, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>The share of valid tickets checked in, 0-1 with 4 decimals; 0 when there are none.</summary>
    public static decimal AttendanceRate(int validTickets, int checkedIn) =>
        validTickets <= 0 ? 0 : Math.Round((decimal)checkedIn / validTickets, 4);
}
