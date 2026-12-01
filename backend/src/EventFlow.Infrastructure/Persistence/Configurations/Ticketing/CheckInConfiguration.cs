using EventFlow.Domain.Catalog;
using EventFlow.Domain.Ticketing;
using EventFlow.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations.Ticketing;

internal sealed class CheckInConfiguration : IEntityTypeConfiguration<CheckIn>
{
    public void Configure(EntityTypeBuilder<CheckIn> builder)
    {
        builder.ToTable("CheckIns", Schemas.Ticketing);
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.CorrectionReason).HasMaxLength(CheckIn.CorrectionReasonMaxLength);
        builder.Property(c => c.ConcurrencyStamp).IsConcurrencyToken();

        // FR-CHK-07 / PRD §12.8: at most one active check-in per ticket. Undone ones stay as history.
        builder.HasIndex(c => c.IssuedTicketId).IsUnique()
            .HasFilter("[Status] = 'Active'").HasDatabaseName("IX_CheckIns_OneActivePerTicket");
        builder.HasIndex(c => new { c.EventId, c.CheckedInAtUtc });

        builder.HasOne<IssuedTicket>().WithMany().HasForeignKey(c => c.IssuedTicketId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Event>().WithMany().HasForeignKey(c => c.EventId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(c => c.CheckedInByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
