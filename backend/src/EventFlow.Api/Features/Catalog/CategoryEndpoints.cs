using EventFlow.Api.Infrastructure.Authorization;
using EventFlow.Application.Catalog;
using EventFlow.Domain.Catalog;
using FastEndpoints;

namespace EventFlow.Api.Features.Catalog;

public sealed record CategoryResponse(Guid Id, string Name, string Slug, string? Description);

public sealed record CategoryAdminResponse(
    Guid Id,
    string Name,
    string Slug,
    string? Description,
    int SortOrder,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc)
{
    public static CategoryAdminResponse From(CategoryAdminView c) =>
        new(c.Id, c.Name, c.Slug, c.Description, c.SortOrder, c.IsActive, c.CreatedAtUtc, c.UpdatedAtUtc);
}

/// <summary>Public: the categories visitors can browse and organizers can choose.</summary>
public sealed class ListCategoriesEndpoint : EndpointWithoutRequest<IReadOnlyList<CategoryResponse>>
{
    private readonly ICategoryService _categories;

    public ListCategoriesEndpoint(ICategoryService categories) => _categories = categories;

    public override void Configure()
    {
        Get("/categories");
        Version(1);
        AllowAnonymous();
        Description(b => b.WithTags("Catalog"));
        Summary(s =>
        {
            s.Summary = "List event categories.";
            s.Description = "Active categories in display order. No sign-in needed.";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var categories = await _categories.ListActiveAsync(ct);
        await Send.OkAsync(categories.Select(c => new CategoryResponse(c.Id, c.Name, c.Slug, c.Description)).ToList(), ct);
    }
}

public sealed class ListAllCategoriesEndpoint : EndpointWithoutRequest<IReadOnlyList<CategoryAdminResponse>>
{
    private readonly ICategoryService _categories;

    public ListAllCategoriesEndpoint(ICategoryService categories) => _categories = categories;

    public override void Configure()
    {
        Get("/admin/categories");
        Version(1);
        Policies(AuthorizationPolicies.Admin);
        Description(b => b.WithTags("Admin"));
        Summary(s => s.Summary = "List all categories, including inactive ones (administrators).");
    }

    public override async Task HandleAsync(CancellationToken ct) =>
        await Send.OkAsync((await _categories.ListAllAsync(ct)).Select(CategoryAdminResponse.From).ToList(), ct);
}

/// <summary>Create/update body. Validation lives in the domain (EventCategory).</summary>
public class CategoryRequest
{
    public string? Name { get; set; }

    /// <summary>Optional: derived from the name when empty.</summary>
    public string? Slug { get; set; }

    public string? Description { get; set; }

    public int SortOrder { get; set; } = 100;

    public bool IsActive { get; set; } = true;

    public CategoryDetails ToDetails() => new(Name, Slug, Description, SortOrder, IsActive);
}

public sealed class CreateCategoryEndpoint : Endpoint<CategoryRequest, CategoryAdminResponse>
{
    private readonly ICategoryService _categories;

    public CreateCategoryEndpoint(ICategoryService categories) => _categories = categories;

    public override void Configure()
    {
        Post("/admin/categories");
        Version(1);
        Policies(AuthorizationPolicies.Admin);
        Description(b => b
            .WithTags("Admin")
            .Produces<CategoryAdminResponse>(StatusCodes.Status201Created)
            .ProducesProblemDetails(StatusCodes.Status409Conflict));
        Summary(s =>
        {
            s.Summary = "Create a category (administrators).";
            s.Description =
                "Name must be unique (case-insensitive). The slug is derived from the name unless given. " +
                "409 CATEGORY_NAME_TAKEN or CATEGORY_SLUG_TAKEN on duplicates.";
        });
    }

    public override async Task HandleAsync(CategoryRequest req, CancellationToken ct)
    {
        var created = await _categories.CreateAsync(req.ToDetails(), ct);
        await Send.ResponseAsync(CategoryAdminResponse.From(created), StatusCodes.Status201Created, ct);
    }
}

public sealed class UpdateCategoryRequest : CategoryRequest
{
    public Guid CategoryId { get; set; }
}

public sealed class UpdateCategoryEndpoint : Endpoint<UpdateCategoryRequest, CategoryAdminResponse>
{
    private readonly ICategoryService _categories;

    public UpdateCategoryEndpoint(ICategoryService categories) => _categories = categories;

    public override void Configure()
    {
        Put("/admin/categories/{categoryId:guid}");
        Version(1);
        Policies(AuthorizationPolicies.Admin);
        Description(b => b
            .WithTags("Admin")
            .ProducesProblemDetails(StatusCodes.Status404NotFound)
            .ProducesProblemDetails(StatusCodes.Status409Conflict));
        Summary(s =>
        {
            s.Summary = "Update a category (administrators).";
            s.Description =
                "Categories are never deleted: set isActive=false to hide one. Existing events keep it. " +
                "Changing the slug changes category URLs (e.g. saved filter links).";
        });
    }

    public override async Task HandleAsync(UpdateCategoryRequest req, CancellationToken ct) =>
        await Send.OkAsync(CategoryAdminResponse.From(await _categories.UpdateAsync(req.CategoryId, req.ToDetails(), ct)), ct);
}
