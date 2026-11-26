using EventFlow.Domain.Catalog;
using EventFlow.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations.Inventory;

internal sealed class InventoryLedgerEntryConfiguration : IEntityTypeConfiguration<InventoryLedgerEntry>
{
    public void Configure(EntityTypeBuilder<InventoryLedgerEntry> builder)
    {
        builder.ToTable("InventoryLedger", Schemas.Inventory, table =>
        {
            table.HasCheckConstraint("CK_InventoryLedger_QuantityPositive", "[Quantity] > 0");
            // Exactly the id that matches the scope is set.
            table.HasCheckConstraint(
                "CK_InventoryLedger_ScopeMatchesItem",
                "([Scope] = 'Event' AND [TicketTypeId] IS NULL AND [EventSlotId] IS NULL)" +
                " OR ([Scope] = 'TicketType' AND [TicketTypeId] IS NOT NULL AND [EventSlotId] IS NULL)" +
                " OR ([Scope] = 'Slot' AND [EventSlotId] IS NOT NULL AND [TicketTypeId] IS NULL)");
        });
        builder.HasKey(e => e.Id);
        builder.Ignore(e => e.ItemId);

        builder.Property(e => e.ReferenceId).HasMaxLength(InventoryLedgerEntry.ReferenceMaxLength);

        builder.HasIndex(e => new { e.EventId, e.CreatedAtUtc });
        builder.HasIndex(e => e.TicketTypeId).HasFilter("[TicketTypeId] IS NOT NULL");
        builder.HasIndex(e => e.EventSlotId).HasFilter("[EventSlotId] IS NOT NULL");
        builder.HasIndex(e => e.BookingId).HasFilter("[BookingId] IS NOT NULL");

        // Evidence must outlive nothing it refers to: deleting an event, ticket type or slot that
        // has ledger rows fails instead of silently erasing the history.
        builder.HasOne<Event>().WithMany().HasForeignKey(e => e.EventId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TicketType>().WithMany().HasForeignKey(e => e.TicketTypeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EventSlot>().WithMany().HasForeignKey(e => e.EventSlotId).OnDelete(DeleteBehavior.Restrict);
    }
}
