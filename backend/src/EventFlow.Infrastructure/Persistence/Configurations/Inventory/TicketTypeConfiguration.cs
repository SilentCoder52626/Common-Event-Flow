using EventFlow.Domain.Catalog;
using EventFlow.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations.Inventory;

internal sealed class TicketTypeConfiguration : IEntityTypeConfiguration<TicketType>
{
    public void Configure(EntityTypeBuilder<TicketType> builder)
    {
        builder.ToTable("TicketTypes", Schemas.Inventory, table =>
        {
            // Database guards (PRD §12.8: non-negative prices and quantities).
            table.HasCheckConstraint("CK_TicketTypes_PriceNotNegative", "[Price] >= 0");
            table.HasCheckConstraint("CK_TicketTypes_QuantityPositive", "[AllocatedQuantity] > 0");
            table.HasCheckConstraint("CK_TicketTypes_PerOrderRange", "[MinPerOrder] >= 1 AND [MaxPerOrder] >= [MinPerOrder]");
            // Inventory counters (PRD §8.4): never negative, never more held than allocated.
            table.HasCheckConstraint("CK_TicketTypes_CountersNotNegative", "[ReservedQuantity] >= 0 AND [ConfirmedQuantity] >= 0");
            table.HasCheckConstraint("CK_TicketTypes_NoOversell", "[ReservedQuantity] + [ConfirmedQuantity] <= [AllocatedQuantity]");
        });
        builder.HasKey(t => t.Id);

        builder.Property(t => t.Name).HasMaxLength(TicketType.NameMaxLength).IsRequired();
        builder.Property(t => t.Description).HasMaxLength(TicketType.DescriptionMaxLength);
        builder.Property(t => t.Price).HasPrecision(18, 4);
        builder.Property(t => t.CurrencyCode).HasMaxLength(3).IsFixedLength().IsUnicode(false).IsRequired();
        builder.Property(t => t.ConcurrencyStamp).IsConcurrencyToken();

        builder.HasIndex(t => new { t.EventId, t.SortOrder });

        builder.HasOne<Event>().WithMany().HasForeignKey(t => t.EventId).OnDelete(DeleteBehavior.Cascade);
    }
}
