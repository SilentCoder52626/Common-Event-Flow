using EventFlow.Application.Catalog;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Catalog;

public sealed class CategoryService : ICategoryService
{
    private readonly AppDbContext _db;
    private readonly ILogger<CategoryService> _logger;

    public CategoryService(AppDbContext db, ILogger<CategoryService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<IReadOnlyList<CategoryView>> ListActiveAsync(CancellationToken cancellationToken) =>
        await _db.EventCategories.AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .Select(c => new CategoryView(c.Id, c.Name, c.Slug, c.Description))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<CategoryAdminView>> ListAllAsync(CancellationToken cancellationToken)
    {
        var categories = await _db.EventCategories.AsNoTracking()
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .ToListAsync(cancellationToken);
        return categories.Select(ToAdminView).ToList();
    }

    public async Task<CategoryAdminView> CreateAsync(CategoryDetails details, CancellationToken cancellationToken)
    {
        var category = EventCategory.Create(details);
        await EnsureUniqueAsync(category, cancellationToken);

        _db.EventCategories.Add(category);
        await SaveAsync(category, cancellationToken);
        _logger.LogWarning("Category {CategoryId} \"{Name}\" created", category.Id, category.Name);
        return ToAdminView(category);
    }

    public async Task<CategoryAdminView> UpdateAsync(Guid categoryId, CategoryDetails details, CancellationToken cancellationToken)
    {
        var category = await _db.EventCategories.SingleOrDefaultAsync(c => c.Id == categoryId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "Category not found.", ErrorType.NotFound);

        category.Update(details);
        await EnsureUniqueAsync(category, cancellationToken);
        await SaveAsync(category, cancellationToken);
        _logger.LogWarning("Category {CategoryId} updated (active: {IsActive})", category.Id, category.IsActive);
        return ToAdminView(category);
    }

    /// <summary>Clear, field-specific conflicts instead of a database error.</summary>
    private async Task EnsureUniqueAsync(EventCategory category, CancellationToken cancellationToken)
    {
        var others = _db.EventCategories.AsNoTracking().Where(c => c.Id != category.Id);
        if (await others.AnyAsync(c => c.NormalizedName == category.NormalizedName, cancellationToken))
        {
            throw Conflict(ErrorCodes.CategoryNameTaken, "name", "Another category already uses this name.");
        }

        if (await others.AnyAsync(c => c.Slug == category.Slug, cancellationToken))
        {
            throw Conflict(ErrorCodes.CategorySlugTaken, "slug", $"The slug '{category.Slug}' is already in use.");
        }
    }

    private async Task SaveAsync(EventCategory category, CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // A concurrent request claimed the same name or slug between the check and the save.
            _db.Entry(category).State = EntityState.Detached;
            throw Conflict(ErrorCodes.Conflict, "name", "Another category with this name or slug was just saved. Try again.");
        }
    }

    private static DomainException Conflict(string code, string field, string message) =>
        new(code, message, ErrorType.Conflict, new Dictionary<string, string[]> { [field] = [message] });

    private static CategoryAdminView ToAdminView(EventCategory c) =>
        new(c.Id, c.Name, c.Slug, c.Description, c.SortOrder, c.IsActive, c.CreatedAtUtc, c.UpdatedAtUtc);
}
