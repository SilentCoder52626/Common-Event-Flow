using EventFlow.Domain.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations.Catalog;

internal sealed class AttendeeFormConfiguration : IEntityTypeConfiguration<AttendeeForm>
{
    public void Configure(EntityTypeBuilder<AttendeeForm> builder)
    {
        builder.ToTable("AttendeeForms", Schemas.Catalog);
        builder.HasKey(f => f.Id);
        builder.HasIndex(f => f.EventId).IsUnique(); // one form per event
        builder.Property(f => f.ConcurrencyStamp).IsConcurrencyToken();

        builder.HasOne<Event>().WithMany().HasForeignKey(f => f.EventId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(f => f.Questions).WithOne().HasForeignKey(q => q.FormId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(f => f.Questions).HasField("_questions").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
