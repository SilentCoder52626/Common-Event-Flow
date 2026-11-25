using EventFlow.Domain.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations.Catalog;

internal sealed class EventPolicyConfiguration : IEntityTypeConfiguration<EventPolicy>
{
    public void Configure(EntityTypeBuilder<EventPolicy> builder)
    {
        builder.ToTable("EventPolicies", Schemas.Catalog, table =>
        {
            table.HasCheckConstraint("CK_EventPolicies_RefundPercent", "[RefundPercent] BETWEEN 0 AND 100");
            table.HasCheckConstraint("CK_EventPolicies_Version", "[Version] >= 1");
        });
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Terms).HasMaxLength(EventPolicy.TermsMaxLength);

        // One row per version; two simultaneous edits cannot both create the same next version.
        builder.HasIndex(p => new { p.EventId, p.Version }).IsUnique();

        builder.HasOne<Event>().WithMany().HasForeignKey(p => p.EventId).OnDelete(DeleteBehavior.Cascade);
    }
}
