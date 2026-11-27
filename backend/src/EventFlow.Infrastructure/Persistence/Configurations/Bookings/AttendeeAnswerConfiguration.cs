using EventFlow.Domain.Bookings;
using EventFlow.Domain.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations.Bookings;

internal sealed class AttendeeAnswerConfiguration : IEntityTypeConfiguration<AttendeeAnswer>
{
    public void Configure(EntityTypeBuilder<AttendeeAnswer> builder)
    {
        builder.ToTable("AttendeeAnswers", Schemas.Bookings);
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.QuestionLabel).HasMaxLength(AttendeeQuestion.LabelMaxLength).IsRequired();
        builder.Property(a => a.Value).HasMaxLength(AttendeeAnswer.ValueMaxLength).IsRequired();

        builder.HasIndex(a => new { a.AttendeeId, a.QuestionId }).IsUnique(); // one answer per question
        builder.HasIndex(a => a.QuestionId);

        // An answered question can only be retired, never deleted (AttendeeForm.Replace).
        builder.HasOne<AttendeeQuestion>().WithMany().HasForeignKey(a => a.QuestionId).OnDelete(DeleteBehavior.Restrict);
    }
}
