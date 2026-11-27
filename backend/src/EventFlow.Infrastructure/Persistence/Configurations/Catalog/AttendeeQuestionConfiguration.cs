using EventFlow.Domain.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations.Catalog;

internal sealed class AttendeeQuestionConfiguration : IEntityTypeConfiguration<AttendeeQuestion>
{
    public void Configure(EntityTypeBuilder<AttendeeQuestion> builder)
    {
        builder.ToTable("AttendeeQuestions", Schemas.Catalog, table =>
            table.HasCheckConstraint("CK_AttendeeQuestions_Range", "[MinValue] IS NULL OR [MaxValue] IS NULL OR [MinValue] <= [MaxValue]"));
        builder.HasKey(q => q.Id);
        // Set in the domain; a question added to a loaded form must be inserted, not updated.
        builder.Property(q => q.Id).ValueGeneratedNever();
        builder.Property(q => q.Label).HasMaxLength(AttendeeQuestion.LabelMaxLength).IsRequired();
        builder.Property(q => q.HelpText).HasMaxLength(AttendeeQuestion.HelpTextMaxLength);
        builder.Property(q => q.Options).HasMaxLength(4000); // JSON array of choices
        builder.HasIndex(q => new { q.FormId, q.SortOrder });
    }
}
