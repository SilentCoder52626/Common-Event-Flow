using EventFlow.Domain.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations.Payments;

internal sealed class PaymentAttemptConfiguration : IEntityTypeConfiguration<PaymentAttempt>
{
    public void Configure(EntityTypeBuilder<PaymentAttempt> builder)
    {
        builder.ToTable("PaymentAttempts", Schemas.Payments);
        builder.HasKey(a => a.Id);
        // Set in the domain: an attempt added to a loaded payment must be inserted.
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.IdempotencyKey).HasMaxLength(PaymentAttempt.IdempotencyKeyMaxLength).IsUnicode(false).IsRequired();
        builder.Property(a => a.RequestReference).HasMaxLength(PaymentAttempt.ReferenceMaxLength);
        builder.Property(a => a.ProviderResponseReference).HasMaxLength(PaymentAttempt.ReferenceMaxLength);
        builder.Property(a => a.RedirectUrl).HasMaxLength(PaymentAttempt.RedirectUrlMaxLength);
        builder.Property(a => a.RedirectMethod).HasMaxLength(10).IsUnicode(false);

        builder.HasIndex(a => new { a.PaymentId, a.AttemptNumber }).IsUnique();
        builder.HasIndex(a => new { a.PaymentId, a.IdempotencyKey }).IsUnique();
    }
}
