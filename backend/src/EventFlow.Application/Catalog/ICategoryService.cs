using EventFlow.Domain.Catalog;

namespace EventFlow.Application.Catalog;

/// <summary>Event categories (FR-ADM-04). Failures throw DomainException.</summary>
public interface ICategoryService
{
    /// <summary>Active categories in display order: what visitors and organizers can pick from.</summary>
    Task<IReadOnlyList<CategoryView>> ListActiveAsync(CancellationToken cancellationToken);

    /// <summary>All categories including inactive ones (administration).</summary>
    Task<IReadOnlyList<CategoryAdminView>> ListAllAsync(CancellationToken cancellationToken);

    Task<CategoryAdminView> CreateAsync(CategoryDetails details, CancellationToken cancellationToken);

    Task<CategoryAdminView> UpdateAsync(Guid categoryId, CategoryDetails details, CancellationToken cancellationToken);
}

public sealed record CategoryView(Guid Id, string Name, string Slug, string? Description);

public sealed record CategoryAdminView(
    Guid Id,
    string Name,
    string Slug,
    string? Description,
    int SortOrder,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);
