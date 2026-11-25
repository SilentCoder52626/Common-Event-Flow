using EventFlow.Domain.Common;
using EventFlow.Domain.Common.Errors;

namespace EventFlow.Domain.Catalog;

/// <summary>
/// A topic events can be filed under (FR-ADM-04), e.g. "Technology". Categories are deactivated,
/// never deleted, so existing events keep their category.
/// </summary>
public sealed class EventCategory : AuditableEntity
{
    public const int NameMinLength = 2;
    public const int NameMaxLength = 60;
    public const int SlugMaxLength = 70;
    public const int DescriptionMaxLength = 300;

    private EventCategory()
    {
        // for EF Core
    }

    public string Name { get; private set; } = string.Empty;

    /// <summary>Upper-cased name for case-insensitive uniqueness, the same way on every database.</summary>
    public string NormalizedName { get; private set; } = string.Empty;

    /// <summary>Used in URLs and filters, e.g. <c>/events?category=technology</c>.</summary>
    public string Slug { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    /// <summary>Lower numbers are listed first; ties are ordered by name.</summary>
    public int SortOrder { get; private set; }

    /// <summary>Inactive categories are hidden from the public list and cannot be chosen for new events.</summary>
    public bool IsActive { get; private set; }

    public static EventCategory Create(CategoryDetails details)
    {
        var category = new EventCategory();
        category.Apply(details);
        return category;
    }

    /// <summary>For migration seed data only: a fixed id keeps seeding stable across environments.</summary>
    public static EventCategory Seed(Guid id, string name, string slug, string description, int sortOrder) => new()
    {
        Id = id,
        Name = name,
        NormalizedName = Normalize(name),
        Slug = slug,
        Description = description,
        SortOrder = sortOrder,
        IsActive = true,
    };

    public void Update(CategoryDetails details) => Apply(details);

    public static string Normalize(string name) => name.Trim().ToUpperInvariant();

    private void Apply(CategoryDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        var errors = new Dictionary<string, string[]>();

        var name = details.Name?.Trim() ?? string.Empty;
        if (name.Length is < NameMinLength or > NameMaxLength)
        {
            errors["name"] = [$"Name must be {NameMinLength}-{NameMaxLength} characters."];
        }

        // An explicit slug wins; otherwise derive one from the name.
        var slug = string.IsNullOrWhiteSpace(details.Slug)
            ? Common.Slug.From(name, SlugMaxLength)
            : details.Slug.Trim();
        if (!Common.Slug.IsValid(slug, SlugMaxLength))
        {
            errors["slug"] = [string.IsNullOrWhiteSpace(details.Slug)
                ? "A URL slug could not be made from this name. Enter one using lowercase letters, numbers and hyphens."
                : "Use lowercase letters, numbers and single hyphens, e.g. arts-culture."];
        }

        var description = string.IsNullOrWhiteSpace(details.Description) ? null : details.Description.Trim();
        if (description?.Length > DescriptionMaxLength)
        {
            errors["description"] = [$"Description must be at most {DescriptionMaxLength} characters."];
        }

        if (details.SortOrder is < 0 or > 10_000)
        {
            errors["sortOrder"] = ["Sort order must be between 0 and 10000."];
        }

        if (errors.Count > 0)
        {
            throw new DomainException(ErrorCodes.ValidationFailed, "The category has invalid fields.", ErrorType.Validation, errors);
        }

        Name = name;
        NormalizedName = Normalize(name);
        Slug = slug;
        Description = description;
        SortOrder = details.SortOrder;
        IsActive = details.IsActive;
    }
}

/// <param name="Name">Display name, unique (case-insensitive).</param>
/// <param name="Slug">Optional; derived from the name when empty.</param>
/// <param name="Description">Optional short description.</param>
/// <param name="SortOrder">Display position; lower first.</param>
/// <param name="IsActive">Whether the category is offered publicly.</param>
public sealed record CategoryDetails(string? Name, string? Slug, string? Description, int SortOrder, bool IsActive);
