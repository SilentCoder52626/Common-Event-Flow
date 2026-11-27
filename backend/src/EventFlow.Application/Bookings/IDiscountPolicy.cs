using EventFlow.Domain.Bookings;

namespace EventFlow.Application.Bookings;

/// <summary>What a discount rule may look at.</summary>
public sealed record DiscountContext(Guid EventId, Guid? UserId, string CurrencyCode, IReadOnlyList<PriceLine> Lines, decimal Subtotal);

/// <summary>
/// The hook for discounts (coupons, early-bird rules; PRD Milestone L). Returns the discount to
/// apply, or null. The pricer clamps it to the subtotal and rounds it to the currency.
/// </summary>
public interface IDiscountPolicy
{
    Task<PriceDiscount?> FindAsync(DiscountContext context, CancellationToken cancellationToken);
}

/// <summary>No discounts yet.</summary>
public sealed class NoDiscounts : IDiscountPolicy
{
    public Task<PriceDiscount?> FindAsync(DiscountContext context, CancellationToken cancellationToken) =>
        Task.FromResult<PriceDiscount?>(null);
}
