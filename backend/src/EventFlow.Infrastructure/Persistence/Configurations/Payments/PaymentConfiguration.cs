using EventFlow.Domain.Bookings;
using EventFlow.Domain.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations.Payments;

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("Payments", Schemas.Payments, table =>
        {
            table.HasCheckConstraint("CK_Payments_AmountPositive", "[Amount] > 0");
            table.HasCheckConstraint("CK_Payments_RefundedWithinAmount", "[RefundedAmount] >= 0 AND [RefundedAmount] <= [Amount]");
        });
        builder.HasKey(p => p.Id);

        builder.Property(p => p.Provider).HasMaxLength(Payment.ProviderMaxLength).IsUnicode(false).IsRequired();
        builder.Property(p => p.MerchantReference).HasMaxLength(Payment.ReferenceLength).IsFixedLength().IsUnicode(false).IsRequired();
        builder.Property(p => p.ProviderTransactionId).HasMaxLength(Payment.ProviderTransactionIdMaxLength);
        builder.Property(p => p.CurrencyCode).HasMaxLength(3).IsFixedLength().IsUnicode(false).IsRequired();
        builder.Property(p => p.FailureCode).HasMaxLength(Payment.FailureCodeMaxLength);
        builder.Property(p => p.FailureMessage).HasMaxLength(Payment.FailureMessageMaxLength);
        builder.Property(p => p.ConcurrencyStamp).IsConcurrencyToken();

        // Our reference is how every provider answer finds its payment.
        builder.HasIndex(p => p.MerchantReference).IsUnique();
        // A provider transaction belongs to one payment: the same news cannot be applied to two.
        builder.HasIndex(p => new { p.Provider, p.ProviderTransactionId }).IsUnique().HasFilter("[ProviderTransactionId] IS NOT NULL");
        // A booking has at most one payment in progress at a time.
        builder.HasIndex(p => p.BookingId).IsUnique()
            .HasFilter("[Status] IN ('Initiated', 'Pending', 'VerificationFailed')")
            .HasDatabaseName("IX_Payments_OneOpenPerBooking");
        builder.HasIndex(p => new { p.BookingId, p.CreatedAtUtc });
        // Work queue for re-verifying unclear payments.
        builder.HasIndex(p => new { p.LastCheckedAtUtc, p.CreatedAtUtc })
            .HasFilter("[Status] IN ('Pending', 'VerificationFailed')").HasDatabaseName("IX_Payments_Unsettled");

        builder.HasOne<Booking>().WithMany().HasForeignKey(p => p.BookingId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(p => p.Attempts).WithOne().HasForeignKey(a => a.PaymentId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(p => p.Attempts).HasField("_attempts").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
