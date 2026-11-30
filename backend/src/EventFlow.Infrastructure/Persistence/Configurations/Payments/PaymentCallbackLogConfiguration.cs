using EventFlow.Domain.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations.Payments;

internal sealed class PaymentCallbackLogConfiguration : IEntityTypeConfiguration<PaymentCallbackLog>
{
    public void Configure(EntityTypeBuilder<PaymentCallbackLog> builder)
    {
        builder.ToTable("PaymentCallbackLog", Schemas.Payments);
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Provider).HasMaxLength(Payment.ProviderMaxLength).IsUnicode(false).IsRequired();
        builder.Property(c => c.ExternalEventId).HasMaxLength(PaymentCallbackLog.ExternalEventIdMaxLength);
        builder.Property(c => c.PayloadHash).HasMaxLength(PaymentCallbackLog.HashLength).IsFixedLength().IsUnicode(false).IsRequired();
        builder.Property(c => c.FailureReason).HasMaxLength(PaymentCallbackLog.FailureReasonMaxLength);

        // Replay detection: the same payload, or the same provider event, seen before.
        builder.HasIndex(c => new { c.Provider, c.PayloadHash });
        builder.HasIndex(c => new { c.Provider, c.ExternalEventId }).HasFilter("[ExternalEventId] IS NOT NULL");
        builder.HasIndex(c => c.PaymentId);

        builder.HasOne<Payment>().WithMany().HasForeignKey(c => c.PaymentId).OnDelete(DeleteBehavior.Restrict);
    }
}
