using EventFlow.Domain.Catalog;
using EventFlow.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations.Catalog;

internal sealed class EventConfiguration : IEntityTypeConfiguration<Event>
{
    public void Configure(EntityTypeBuilder<Event> builder)
    {
        builder.ToTable("Events", Schemas.Catalog, table =>
        {
            // Database-level guards in addition to the domain rules (PRD §12.8).
            table.HasCheckConstraint("CK_Events_EndsAfterStart", "[EndsAtUtc] > [StartsAtUtc]");
            table.HasCheckConstraint("CK_Events_CapacityPositive", "[Capacity] IS NULL OR [Capacity] > 0");
        });
        builder.HasKey(e => e.Id);

        builder.Property(e => e.Title).HasMaxLength(Event.TitleMaxLength).IsRequired();
        builder.Property(e => e.Slug).HasMaxLength(Event.SlugMaxLength).IsUnicode(false).IsRequired();
        builder.Property(e => e.Summary).HasMaxLength(Event.SummaryMaxLength);
        builder.Property(e => e.Description).HasMaxLength(Event.DescriptionMaxLength);
        builder.Property(e => e.TimeZoneId).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.Property(e => e.RowVersion).IsRowVersion();

        builder.HasIndex(e => e.Slug).IsUnique();
        builder.HasIndex(e => new { e.OrganizerUserId, e.StartsAtUtc }); // "my events"
        builder.HasIndex(e => new { e.Status, e.StartsAtUtc });         // public listings (Phase 4)
        builder.HasIndex(e => e.CategoryId);

        // Restrict: neither an account nor a category can be deleted out from under its events.
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(e => e.OrganizerUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EventCategory>().WithMany().HasForeignKey(e => e.CategoryId).OnDelete(DeleteBehavior.Restrict);
    }
}
