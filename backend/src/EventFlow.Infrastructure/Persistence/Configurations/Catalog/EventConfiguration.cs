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
            table.HasCheckConstraint("CK_Events_CountersNotNegative", "[ReservedQuantity] >= 0 AND [ConfirmedQuantity] >= 0");
            table.HasCheckConstraint("CK_Events_NoOversell", "[Capacity] IS NULL OR [ReservedQuantity] + [ConfirmedQuantity] <= [Capacity]");
        });
        builder.HasKey(e => e.Id);

        builder.Property(e => e.Title).HasMaxLength(Event.TitleMaxLength).IsRequired();
        builder.Property(e => e.Slug).HasMaxLength(Event.SlugMaxLength).IsUnicode(false).IsRequired();
        builder.Property(e => e.Summary).HasMaxLength(Event.SummaryMaxLength);
        builder.Property(e => e.Description).HasMaxLength(Event.DescriptionMaxLength);
        builder.Property(e => e.TimeZoneId).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.Property(e => e.ConcurrencyStamp).IsConcurrencyToken();
        builder.Property(e => e.CancellationReason).HasMaxLength(Event.CancellationReasonMaxLength);
        builder.Property(e => e.ModerationReason).HasMaxLength(Event.ModerationReasonMaxLength);

        builder.HasIndex(e => e.Slug).IsUnique();
        builder.HasIndex(e => new { e.OrganizerUserId, e.StartsAtUtc }); // "my events"
        builder.HasIndex(e => new { e.Status, e.StartsAtUtc });         // public listings (Phase 4)
        builder.HasIndex(e => e.CategoryId);

        // Venue and online access sit in their own tables (one row per event at most), keeping the
        // events table lean for listings and the private join link out of listing queries' rows.
        builder.OwnsOne(e => e.Venue, venue =>
        {
            venue.ToTable("EventVenues", Schemas.Catalog);
            venue.WithOwner().HasForeignKey("EventId");
            venue.Property(v => v.VenueName).HasMaxLength(EventVenue.NameMaxLength).IsRequired();
            venue.Property(v => v.AddressLine).HasMaxLength(EventVenue.AddressMaxLength).IsRequired();
            venue.Property(v => v.City).HasMaxLength(EventVenue.CityMaxLength).IsRequired();
            venue.Property(v => v.Region).HasMaxLength(EventVenue.RegionMaxLength);
            venue.Property(v => v.CountryCode).HasMaxLength(2).IsFixedLength().IsUnicode(false).IsRequired();
            venue.Property(v => v.Latitude).HasPrecision(9, 6);
            venue.Property(v => v.Longitude).HasPrecision(9, 6);
            venue.Property(v => v.Instructions).HasMaxLength(EventVenue.InstructionsMaxLength);
            venue.HasIndex(v => v.City); // location filter (Phase 4.1)
        });

        builder.OwnsOne(e => e.Online, online =>
        {
            online.ToTable("EventOnlineAccess", Schemas.Catalog);
            online.WithOwner().HasForeignKey("EventId");
            online.Property(o => o.Platform).HasConversion<string>().HasMaxLength(30);
            online.Property(o => o.JoinUrl).HasMaxLength(EventOnlineAccess.JoinUrlMaxLength);
            online.Property(o => o.JoinInstructions).HasMaxLength(EventOnlineAccess.JoinInstructionsMaxLength);
        });

        // Restrict: neither an account nor a category can be deleted out from under its events.
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(e => e.OrganizerUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EventCategory>().WithMany().HasForeignKey(e => e.CategoryId).OnDelete(DeleteBehavior.Restrict);
    }
}
