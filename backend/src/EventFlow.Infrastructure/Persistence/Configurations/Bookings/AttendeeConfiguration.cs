using EventFlow.Domain.Bookings;
using EventFlow.Domain.Common;
using EventFlow.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations.Bookings;

internal sealed class AttendeeConfiguration : IEntityTypeConfiguration<Attendee>
{
    public void Configure(EntityTypeBuilder<Attendee> builder)
    {
        builder.ToTable("Attendees", Schemas.Bookings);
        builder.HasKey(a => a.Id);
        // Ids are set in the domain. Not database-generated, so a new child added to a loaded
        // booking is inserted (EF would otherwise take a set key to mean an existing row).
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.FullName).HasMaxLength(Attendee.NameMaxLength).IsRequired();
        builder.Property(a => a.Email).HasMaxLength(ContactRules.EmailMaxLength).IsRequired();
        builder.Property(a => a.Phone).HasMaxLength(Attendee.PhoneMaxLength);

        builder.HasIndex(a => new { a.BookingId, a.Position });

        builder.HasMany(a => a.Answers).WithOne().HasForeignKey(x => x.AttendeeId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(a => a.Answers).HasField("_answers").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasIndex(a => a.UserId);

        // The booking already removes its attendees; a second cascade path is not allowed (SQL Server).
        builder.HasOne<BookingItem>().WithMany().HasForeignKey(a => a.BookingItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
