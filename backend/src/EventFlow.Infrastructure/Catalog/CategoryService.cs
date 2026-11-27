using EventFlow.Application.Catalog;
using EventFlow.Application.Common;
using EventFlow.Domain.Catalog;
using EventFlow.Domain.Common.Errors;
using EventFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EventFlow.Infrastructure.Catalog;

public sealed class CategoryService : ICategoryService
{
    private readonly AppDbContext _db;
    private readonly IAuditTrail _audit;
    private readonly ILogger<CategoryService> _logger;
    private readonly IPublicCatalogCache _cache;

    public CategoryService(AppDbContext db, IAuditTrail audit, ILogger<CategoryService> logger, IPublicCatalogCache cache)
    {
        _cache = cache;
        _db = db;
        _audit = audit;
        _logger = logger;
    }

    public Task<IReadOnlyList<CategoryView>> ListActiveAsync(CancellationToken cancellationToken) =>
        _cache.GetOrLoadAsync<IReadOnlyList<CategoryView>>(
            "categories:active",
            async ct => await _db.EventCategories.AsNoTracking()
                .Where(c => c.IsActive)
                .OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
                .Select(c => new CategoryView(c.Id, c.Name, c.Slug, c.Description))
                .ToListAsync(ct),
            cancellationToken);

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
        _audit.Record(AuditActions.CategoryCreated, nameof(EventCategory), category.Id, after: Snapshot(category));
        await SaveAsync(category, cancellationToken);
        _logger.LogInformation("Category {CategoryId} \"{Name}\" created", category.Id, category.Name);
        return ToAdminView(category);
    }

    public async Task<CategoryAdminView> UpdateAsync(Guid categoryId, CategoryDetails details, CancellationToken cancellationToken)
    {
        var category = await _db.EventCategories.SingleOrDefaultAsync(c => c.Id == categoryId, cancellationToken)
            ?? throw new DomainException(ErrorCodes.NotFound, "Category not found.", ErrorType.NotFound);

        var before = Snapshot(category);
        category.Update(details);
        await EnsureUniqueAsync(category, cancellationToken);
        var (changedBefore, changedAfter) = AuditDiff.Changes(before, Snapshot(category));
        if (changedAfter is not null)
        {
            _audit.Record(AuditActions.CategoryUpdated, nameof(EventCategory), category.Id, changedBefore, changedAfter);
        }
        await SaveAsync(category, cancellationToken);
        _logger.LogInformation("Category {CategoryId} updated (active: {IsActive})", category.Id, category.IsActive);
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

    private static Dictionary<string, object?> Snapshot(EventCategory c) => new()
    {
        ["name"] = c.Name,
        ["slug"] = c.Slug,
        ["description"] = c.Description,
        ["sortOrder"] = c.SortOrder,
        ["isActive"] = c.IsActive,
    };

    private static CategoryAdminView ToAdminView(EventCategory c) =>
        new(c.Id, c.Name, c.Slug, c.Description, c.SortOrder, c.IsActive, c.CreatedAtUtc, c.UpdatedAtUtc);
}
