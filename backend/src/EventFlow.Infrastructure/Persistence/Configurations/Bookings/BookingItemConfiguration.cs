using EventFlow.Domain.Bookings;
using EventFlow.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations.Bookings;

internal sealed class BookingItemConfiguration : IEntityTypeConfiguration<BookingItem>
{
    public void Configure(EntityTypeBuilder<BookingItem> builder)
    {
        builder.ToTable("BookingItems", Schemas.Bookings, table =>
        {
            table.HasCheckConstraint("CK_BookingItems_QuantityPositive", "[Quantity] > 0");
            table.HasCheckConstraint("CK_BookingItems_PriceNotNegative", "[UnitPrice] >= 0");
            table.HasCheckConstraint("CK_BookingItems_LineTotal", "[LineTotal] = [UnitPrice] * [Quantity]");
            table.HasCheckConstraint("CK_BookingItems_TicketOrSlot", "[TicketTypeId] IS NOT NULL OR [EventSlotId] IS NOT NULL");
        });
        builder.HasKey(i => i.Id);
        // Ids are set in the domain. Not database-generated, so a new child added to a loaded
        // booking is inserted (EF would otherwise take a set key to mean an existing row).
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.DescriptionSnapshot).HasMaxLength(BookingItem.DescriptionMaxLength).IsRequired();
        builder.Property(i => i.CurrencyCode).HasMaxLength(3).IsFixedLength().IsUnicode(false).IsRequired();

        builder.HasIndex(i => new { i.BookingId, i.SortOrder });

        // A sold ticket type or slot can never be deleted from under a booking (it is deactivated instead).
        builder.HasOne<TicketType>().WithMany().HasForeignKey(i => i.TicketTypeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EventSlot>().WithMany().HasForeignKey(i => i.EventSlotId).OnDelete(DeleteBehavior.Restrict);
    }
}
