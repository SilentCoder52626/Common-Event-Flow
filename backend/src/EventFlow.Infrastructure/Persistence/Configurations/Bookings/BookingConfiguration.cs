using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using EventFlow.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations.Bookings;

internal sealed class BookingConfiguration : IEntityTypeConfiguration<Booking>
{
    public void Configure(EntityTypeBuilder<Booking> builder)
    {
        builder.ToTable("Bookings", Schemas.Bookings, table =>
        {
            // Money can never be negative, and the total always adds up (PRD §12.8).
            table.HasCheckConstraint(
                "CK_Bookings_AmountsNotNegative",
                "[Subtotal] >= 0 AND [DiscountAmount] >= 0 AND [FeeAmount] >= 0 AND [TaxAmount] >= 0 AND [TotalAmount] >= 0");
            table.HasCheckConstraint(
                "CK_Bookings_TotalAddsUp", "[TotalAmount] = [Subtotal] - [DiscountAmount] + [FeeAmount] + [TaxAmount]");
            // An unpaid booking always has a deadline, so the expiry job can find it.
            table.HasCheckConstraint(
                "CK_Bookings_PendingHasExpiry", "[Status] <> 'PendingPayment' OR [ExpiresAtUtc] IS NOT NULL");
        });
        builder.HasKey(b => b.Id);

        builder.Property(b => b.PublicBookingNumber).HasMaxLength(Booking.NumberLength).IsFixedLength().IsUnicode(false).IsRequired();
        builder.Property(b => b.IdempotencyKey).HasMaxLength(Booking.IdempotencyKeyMaxLength).IsUnicode(false).IsRequired();
        builder.Property(b => b.CurrencyCode).HasMaxLength(3).IsFixedLength().IsUnicode(false).IsRequired();
        builder.Property(b => b.CancellationReason).HasMaxLength(BookingStatusChange.ReasonMaxLength);
        builder.Property(b => b.ConcurrencyStamp).IsConcurrencyToken();

        builder.OwnsOne(b => b.Policy, policy =>
        {
            policy.Property(p => p.EventPolicyId).HasColumnName("PolicyId");
            policy.Property(p => p.PolicyVersion).HasColumnName("PolicyVersion");
            policy.Property(p => p.AttendeeCancellationAllowed).HasColumnName("PolicyAttendeeCancellationAllowed");
            policy.Property(p => p.CancellationDeadlineHours).HasColumnName("PolicyCancellationDeadlineHours");
            policy.Property(p => p.RefundPercent).HasColumnName("PolicyRefundPercent");
            policy.Property(p => p.OrganizerMayCancelBookings).HasColumnName("PolicyOrganizerMayCancel");
            policy.Property(p => p.ReleaseInventoryOnCancellation).HasColumnName("PolicyReleaseInventoryOnCancellation");
        });
        builder.Navigation(b => b.Policy).IsRequired();

        builder.HasIndex(b => b.PublicBookingNumber).IsUnique();
        // FR-BKG-13: one booking per client request, per user.
        builder.HasIndex(b => new { b.UserId, b.IdempotencyKey }).IsUnique();
        builder.HasIndex(b => new { b.UserId, b.CreatedAtUtc }); // "my bookings", newest first
        builder.HasIndex(b => new { b.EventId, b.Status }); // organizer lists and reports
        // The expiry job's work queue: only unpaid bookings, by deadline.
        builder.HasIndex(b => b.ExpiresAtUtc).HasFilter("[Status] = 'PendingPayment'").HasDatabaseName("IX_Bookings_PendingExpiry");

        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(b => b.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Event>().WithMany().HasForeignKey(b => b.EventId).OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(b => b.Items).WithOne().HasForeignKey(i => i.BookingId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(b => b.Attendees).WithOne().HasForeignKey(a => a.BookingId).OnDelete(DeleteBehavior.Cascade);
        // History is evidence: it never cascades away.
        builder.HasMany(b => b.History).WithOne().HasForeignKey(h => h.BookingId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(b => b.Items).HasField("_items").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(b => b.Attendees).HasField("_attendees").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(b => b.History).HasField("_history").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
