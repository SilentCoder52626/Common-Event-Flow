using EventFlow.Infrastructure.Admin;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations;

internal sealed class PlatformSettingsConfiguration : IEntityTypeConfiguration<PlatformSettingsRecord>
{
    public void Configure(EntityTypeBuilder<PlatformSettingsRecord> builder)
    {
        builder.ToTable("Settings", Schemas.Platform, t => t.HasCheckConstraint("CK_Settings_Singleton", "[Id] = 1"));
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.PausedProviders).HasMaxLength(PlatformSettingsRecord.PausedProvidersMaxLength).IsUnicode(false).IsRequired();
        builder.Property(s => s.ConcurrencyStamp).IsConcurrencyToken();
    }
}
