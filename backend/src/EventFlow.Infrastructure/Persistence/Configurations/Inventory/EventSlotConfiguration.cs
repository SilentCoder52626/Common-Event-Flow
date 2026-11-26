using EventFlow.Domain.Catalog;
using EventFlow.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations.Inventory;

internal sealed class EventSlotConfiguration : IEntityTypeConfiguration<EventSlot>
{
    public void Configure(EntityTypeBuilder<EventSlot> builder)
    {
        builder.ToTable("EventSlots", Schemas.Inventory, table =>
        {
            table.HasCheckConstraint("CK_EventSlots_EndsAfterStart", "[EndsAtUtc] > [StartsAtUtc]");
            table.HasCheckConstraint("CK_EventSlots_CapacityPositive", "[Capacity] > 0");
            table.HasCheckConstraint("CK_EventSlots_PriceNotNegative", "[Price] IS NULL OR [Price] >= 0");
            table.HasCheckConstraint("CK_EventSlots_PerOrderRange", "[MinPerOrder] >= 1 AND [MaxPerOrder] >= [MinPerOrder]");
            table.HasCheckConstraint("CK_EventSlots_CountersNotNegative", "[ReservedQuantity] >= 0 AND [ConfirmedQuantity] >= 0");
            table.HasCheckConstraint("CK_EventSlots_NoOversell", "[ReservedQuantity] + [ConfirmedQuantity] <= [Capacity]");
        });
        builder.HasKey(s => s.Id);

        builder.Property(s => s.Name).HasMaxLength(EventSlot.NameMaxLength).IsRequired();
        builder.Property(s => s.Description).HasMaxLength(EventSlot.DescriptionMaxLength);
        builder.Property(s => s.Room).HasMaxLength(EventSlot.PlaceMaxLength);
        builder.Property(s => s.HostName).HasMaxLength(EventSlot.PlaceMaxLength);
        builder.Property(s => s.Price).HasPrecision(18, 4);
        builder.Property(s => s.CurrencyCode).HasMaxLength(3).IsFixedLength().IsUnicode(false);
        builder.Property(s => s.CancellationReason).HasMaxLength(EventSlot.CancellationReasonMaxLength);
        builder.Property(s => s.ConcurrencyStamp).IsConcurrencyToken();

        builder.HasIndex(s => new { s.EventId, s.StartsAtUtc }); // schedule order

        builder.HasOne<Event>().WithMany().HasForeignKey(s => s.EventId).OnDelete(DeleteBehavior.Cascade);
    }
}
