using EventFlow.Domain.Organizers;
using EventFlow.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations.Organizers;

internal sealed class OrganizerProfileConfiguration : IEntityTypeConfiguration<OrganizerProfile>
{
    public void Configure(EntityTypeBuilder<OrganizerProfile> builder)
    {
        builder.ToTable("OrganizerProfiles", Schemas.Organizers);
        builder.HasKey(p => p.Id);

        builder.Property(p => p.DisplayName).HasMaxLength(OrganizerProfileRules.DisplayNameMaxLength).IsRequired();
        builder.Property(p => p.Description).HasMaxLength(OrganizerProfileRules.DescriptionMaxLength);
        builder.Property(p => p.LogoUrl).HasMaxLength(OrganizerProfileRules.UrlMaxLength);
        builder.Property(p => p.WebsiteUrl).HasMaxLength(OrganizerProfileRules.UrlMaxLength);
        builder.Property(p => p.PublicEmail).HasMaxLength(OrganizerProfileRules.EmailMaxLength);
        builder.Property(p => p.PublicPhone).HasMaxLength(20);

        // One profile per user, enforced by the database as well as the service.
        builder.HasIndex(p => p.UserId).IsUnique();

        // Restrict, not cascade: deleting an account with an organizer profile (and, later, its
        // events and bookings) needs an explicit retention-aware process (FR-ACC-11).
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        // A small, always-loaded list: stored as a JSON column instead of a separate table.
        builder.OwnsMany(p => p.SocialLinks, links =>
        {
            links.ToJson();
            links.Property(l => l.Platform).HasConversion<string>();
        });
    }
}
