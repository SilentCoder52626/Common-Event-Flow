using EventFlow.Domain.Notifications;
using EventFlow.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations.Notifications;

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("Notifications", Schemas.Notifications);
        builder.HasKey(n => n.Id);
        builder.Property(n => n.Id).ValueGeneratedNever();
        builder.Property(n => n.Type).HasMaxLength(Notification.TypeMaxLength).IsUnicode(false).IsRequired();
        builder.Property(n => n.RecipientAddress).HasMaxLength(Notification.AddressMaxLength).IsRequired();
        builder.Property(n => n.RecipientName).HasMaxLength(Notification.NameMaxLength);
        builder.Property(n => n.Subject).HasMaxLength(Notification.SubjectMaxLength).IsRequired();
        builder.Property(n => n.LastError).HasMaxLength(Notification.ErrorMaxLength);
        builder.Property(n => n.Body).HasMaxLength(Notification.BodyMaxLength);
        builder.Property(n => n.Link).HasMaxLength(Notification.LinkMaxLength);
        builder.Property(n => n.ConcurrencyStamp).IsConcurrencyToken();

        builder.HasMany(n => n.Attempts).WithOne().HasForeignKey(a => a.NotificationId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(n => n.Attempts).UsePropertyAccessMode(PropertyAccessMode.Field);

        // The sender's queue: due email notifications, oldest first.
        builder.HasIndex(n => n.NextAttemptAtUtc).HasFilter("[Status] = 'Pending'").HasDatabaseName("IX_Notifications_Due");
        // The inbox: a person's in-app entries newest first, and their unread count.
        builder.HasIndex(n => new { n.UserId, n.CreatedAtUtc }).HasFilter("[Channel] = 'InApp'").HasDatabaseName("IX_Notifications_Inbox");
        builder.HasIndex(n => n.UserId).HasFilter("[Channel] = 'InApp' AND [ReadAtUtc] IS NULL").HasDatabaseName("IX_Notifications_Unread");
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(n => n.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class NotificationDeliveryAttemptConfiguration : IEntityTypeConfiguration<NotificationDeliveryAttempt>
{
    public void Configure(EntityTypeBuilder<NotificationDeliveryAttempt> builder)
    {
        builder.ToTable("NotificationDeliveryAttempts", Schemas.Notifications);
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Provider).HasMaxLength(NotificationDeliveryAttempt.ProviderMaxLength).IsUnicode(false).IsRequired();
        builder.Property(a => a.Error).HasMaxLength(Notification.ErrorMaxLength);
        builder.HasIndex(a => new { a.NotificationId, a.AttemptNumber }).IsUnique();
    }
}
