using EventFlow.Domain.Bookings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations.Bookings;

internal sealed class BookingStatusChangeConfiguration : IEntityTypeConfiguration<BookingStatusChange>
{
    public void Configure(EntityTypeBuilder<BookingStatusChange> builder)
    {
        builder.ToTable("BookingStatusHistory", Schemas.Bookings);
        builder.HasKey(h => h.Id);
        // Ids are set in the domain. Not database-generated, so a new child added to a loaded
        // booking is inserted (EF would otherwise take a set key to mean an existing row).
        builder.Property(h => h.Id).ValueGeneratedNever();
        builder.Property(h => h.Reason).HasMaxLength(BookingStatusChange.ReasonMaxLength);
        builder.HasIndex(h => new { h.BookingId, h.CreatedAtUtc });
    }
}
