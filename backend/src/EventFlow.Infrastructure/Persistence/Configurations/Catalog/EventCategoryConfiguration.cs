using EventFlow.Domain.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EventFlow.Infrastructure.Persistence.Configurations.Catalog;

internal sealed class EventCategoryConfiguration : IEntityTypeConfiguration<EventCategory>
{
    public void Configure(EntityTypeBuilder<EventCategory> builder)
    {
        builder.ToTable("EventCategories", Schemas.Catalog);
        builder.HasKey(c => c.Id);

        builder.Property(c => c.Name).HasMaxLength(EventCategory.NameMaxLength).IsRequired();
        builder.Property(c => c.NormalizedName).HasMaxLength(EventCategory.NameMaxLength).IsRequired();
        builder.Property(c => c.Slug).HasMaxLength(EventCategory.SlugMaxLength).IsUnicode(false).IsRequired();
        builder.Property(c => c.Description).HasMaxLength(EventCategory.DescriptionMaxLength);

        // Unique in the database too: "Music" and "music" share a normalized name.
        builder.HasIndex(c => c.NormalizedName).IsUnique();
        builder.HasIndex(c => c.Slug).IsUnique();
        builder.HasIndex(c => new { c.IsActive, c.SortOrder });

        builder.HasData(CategorySeed.All);
    }
}

/// <summary>
/// Starter topics for the Nepal launch. Event *formats* (conference, workshop, webinar…) are a
/// separate field on the event, not categories. Fixed ids keep the seed stable; administrators
/// can rename, reorder or deactivate these like any other category.
/// </summary>
internal static class CategorySeed
{
    private static readonly DateTimeOffset SeededAt = new(2026, 11, 25, 0, 0, 0, TimeSpan.Zero);

    public static readonly EventCategory[] All =
    [
        Make("0b6c1f0a-1d1e-4c51-9a01-000000000001", "Technology", "technology", "Software, startups, AI, data and digital skills.", 10),
        Make("0b6c1f0a-1d1e-4c51-9a01-000000000002", "Business & Professional", "business-professional", "Entrepreneurship, finance, marketing and careers.", 20),
        Make("0b6c1f0a-1d1e-4c51-9a01-000000000003", "Education & Training", "education-training", "Courses, workshops, seminars and certifications.", 30),
        Make("0b6c1f0a-1d1e-4c51-9a01-000000000004", "Arts & Culture", "arts-culture", "Exhibitions, film, literature, heritage and festivals.", 40),
        Make("0b6c1f0a-1d1e-4c51-9a01-000000000005", "Music & Performance", "music-performance", "Concerts, theatre, dance and comedy.", 50),
        Make("0b6c1f0a-1d1e-4c51-9a01-000000000006", "Health & Wellness", "health-wellness", "Health talks, yoga, meditation and mental wellbeing.", 60),
        Make("0b6c1f0a-1d1e-4c51-9a01-000000000007", "Sports & Fitness", "sports-fitness", "Tournaments, runs, classes and outdoor fitness.", 70),
        Make("0b6c1f0a-1d1e-4c51-9a01-000000000008", "Community & Social", "community-social", "Meetups, volunteering, networking and social causes.", 80),
        Make("0b6c1f0a-1d1e-4c51-9a01-000000000009", "Food & Drink", "food-drink", "Tastings, cooking classes and food festivals.", 90),
        Make("0b6c1f0a-1d1e-4c51-9a01-00000000000a", "Travel & Outdoors", "travel-outdoors", "Treks, tours, camps and nature experiences.", 100),
        Make("0b6c1f0a-1d1e-4c51-9a01-00000000000b", "Other", "other", "Events that do not fit another category.", 1000),
    ];

    private static EventCategory Make(string id, string name, string slug, string description, int sortOrder)
    {
        var category = EventCategory.Seed(Guid.Parse(id), name, slug, description, sortOrder);
        category.CreatedAtUtc = SeededAt;
        return category;
    }
}
