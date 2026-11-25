using EventFlow.Domain.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations.Catalog;

internal sealed class EventMediaConfiguration : IEntityTypeConfiguration<EventMedia>
{
    public void Configure(EntityTypeBuilder<EventMedia> builder)
    {
        builder.ToTable("EventMedia", Schemas.Catalog);
        builder.HasKey(m => m.Id);
        builder.Property(m => m.StorageKey).HasMaxLength(200).IsUnicode(false).IsRequired();
        builder.Property(m => m.ContentType).HasMaxLength(50).IsUnicode(false).IsRequired();
        builder.HasIndex(m => m.StorageKey).IsUnique();
        builder.HasIndex(m => new { m.EventId, m.Kind, m.SortOrder });

        // At most one cover per event, enforced by the database too.
        builder.HasIndex(m => m.EventId)
            .IsUnique()
            .HasFilter("[Kind] = 'Cover'")
            .HasDatabaseName("UX_EventMedia_OneCoverPerEvent");

        builder.HasOne<Event>().WithMany().HasForeignKey(m => m.EventId).OnDelete(DeleteBehavior.Cascade);
    }
}
