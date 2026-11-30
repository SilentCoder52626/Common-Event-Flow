using EventFlow.Domain.Bookings;
using EventFlow.Domain.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations.Payments;

internal sealed class RefundConfiguration : IEntityTypeConfiguration<Refund>
{
    public void Configure(EntityTypeBuilder<Refund> builder)
    {
        builder.ToTable("Refunds", Schemas.Payments, table => table.HasCheckConstraint("CK_Refunds_AmountPositive", "[Amount] > 0"));
        builder.HasKey(r => r.Id);
        builder.Property(r => r.CurrencyCode).HasMaxLength(3).IsFixedLength().IsUnicode(false).IsRequired();
        builder.Property(r => r.Reason).HasMaxLength(Refund.ReasonMaxLength).IsRequired();
        builder.Property(r => r.ProviderRefundReference).HasMaxLength(Refund.ReferenceMaxLength);
        builder.Property(r => r.FailureMessage).HasMaxLength(Refund.ReasonMaxLength);

        // One refund in progress per payment at a time, so two can never overspend what was paid.
        builder.HasIndex(r => r.PaymentId).IsUnique()
            .HasFilter("[Status] IN ('Pending', 'Processing')").HasDatabaseName("IX_Refunds_OneInFlightPerPayment");
        builder.HasIndex(r => new { r.PaymentId, r.RequestedAtUtc });
        builder.HasIndex(r => r.BookingId);
        // Work queue for sending and polling refunds.
        builder.HasIndex(r => r.RequestedAtUtc).HasFilter("[Status] IN ('Pending', 'Processing')").HasDatabaseName("IX_Refunds_InFlight");

        builder.HasOne<Payment>().WithMany().HasForeignKey(r => r.PaymentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Booking>().WithMany().HasForeignKey(r => r.BookingId).OnDelete(DeleteBehavior.Restrict);
    }
}
