using EventFlow.Infrastructure.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations;

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("AuditLog", Schemas.Audit);
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Action).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.Property(a => a.EntityType).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.Property(a => a.CorrelationId).HasMaxLength(64).IsUnicode(false);

        // "History of this record", "what did this user do", and time-range browsing (Phase 9.5).
        builder.HasIndex(a => new { a.EntityType, a.EntityId, a.CreatedAtUtc });
        builder.HasIndex(a => new { a.ActorUserId, a.CreatedAtUtc });
        builder.HasIndex(a => a.CreatedAtUtc);

        // Deliberately no foreign keys: audit history must outlive the records and accounts it mentions.
    }
}
