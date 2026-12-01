using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Ticketing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations.Ticketing;

internal sealed class IssuedTicketConfiguration : IEntityTypeConfiguration<IssuedTicket>
{
    public void Configure(EntityTypeBuilder<IssuedTicket> builder)
    {
        builder.ToTable("IssuedTickets", Schemas.Ticketing);
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.PublicCode).HasMaxLength(IssuedTicket.CodeLength).IsFixedLength().IsUnicode(false).IsRequired();
        builder.Property(t => t.TokenHash).HasMaxLength(IssuedTicket.TokenHashLength).IsFixedLength().IsRequired();
        builder.Property(t => t.VoidReason).HasMaxLength(IssuedTicket.VoidReasonMaxLength);
        builder.Property(t => t.ConcurrencyStamp).IsConcurrencyToken();

        // FR-CHK-01: one ticket per attendee; PRD §12.8: unique public code. A scan looks up the token hash.
        builder.HasIndex(t => t.AttendeeId).IsUnique();
        builder.HasIndex(t => t.PublicCode).IsUnique();
        builder.HasIndex(t => t.TokenHash).IsUnique();
        builder.HasIndex(t => t.BookingId);
        builder.HasIndex(t => new { t.EventId, t.Status });

        builder.HasOne<Booking>().WithMany().HasForeignKey(t => t.BookingId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Attendee>().WithMany().HasForeignKey(t => t.AttendeeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BookingItem>().WithMany().HasForeignKey(t => t.BookingItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Event>().WithMany().HasForeignKey(t => t.EventId).OnDelete(DeleteBehavior.Restrict);
    }
}
