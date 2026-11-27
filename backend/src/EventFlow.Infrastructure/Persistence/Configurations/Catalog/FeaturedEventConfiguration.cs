using EventFlow.Domain.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations.Catalog;

internal sealed class FeaturedEventConfiguration : IEntityTypeConfiguration<FeaturedEvent>
{
    public void Configure(EntityTypeBuilder<FeaturedEvent> builder)
    {
        builder.ToTable("FeaturedEvents", Schemas.Catalog);
        builder.HasKey(f => f.EventId); // an event is featured at most once
        builder.HasIndex(f => f.FeaturedAtUtc); // newest picks first

        builder.HasOne<Event>().WithMany().HasForeignKey(f => f.EventId).OnDelete(DeleteBehavior.Cascade);
    }
}
