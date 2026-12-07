using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Orbitcart.BuildingBlocks.Auth;
using Orbitcart.BuildingBlocks.Paging;
using Orbitcart.BuildingBlocks.Validation;
using Orbitcart.Catalog.Api.Contracts;
using Orbitcart.Catalog.Api.Data;
using Orbitcart.Catalog.Api.Domain;

namespace Orbitcart.Catalog.Api.Endpoints;

public static class CatalogEndpoints
{
    public static IEndpointRouteBuilder MapCategoryEndpoints(this IEndpointRouteBuilder app)
    {
        var categories = app.MapGroup("/api/categories").WithTags("Categories");
        categories.MapGet("/", ListCategories);
        categories.MapPost("/", CreateCategory).WithValidation<CreateCategoryRequest>().RequireAuthorization(Policies.Admin);
        return app;
    }

    public static IEndpointRouteBuilder MapProductEndpoints(this IEndpointRouteBuilder app)
    {
        var products = app.MapGroup("/api/products").WithTags("Products");
        products.MapGet("/", SearchProducts);
        products.MapGet("/{id:guid}", GetProduct);
        products.MapPost("/", CreateProduct).WithValidation<ProductRequest>().RequireAuthorization(Policies.Admin);
        products.MapPut("/{id:guid}", UpdateProduct).WithValidation<ProductRequest>().RequireAuthorization(Policies.Admin);
        products.MapDelete("/{id:guid}", DeactivateProduct).RequireAuthorization(Policies.Admin);
        return app;
    }

    private static async Task<Ok<List<CategoryResponse>>> ListCategories(CatalogDbContext db, CancellationToken ct) =>
        TypedResults.Ok(await db.Categories.AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new CategoryResponse(c.Id, c.Name, c.Slug, c.Description))
            .ToListAsync(ct));

    private static async Task<Results<Created<CategoryResponse>, ProblemHttpResult>> CreateCategory(
        CreateCategoryRequest request, CatalogDbContext db, CancellationToken ct)
    {
        var name = request.Name.Trim();
        var slug = string.IsNullOrWhiteSpace(request.Slug) ? Category.ToSlug(name) : request.Slug;
        if (await db.Categories.AnyAsync(c => c.Name == name || c.Slug == slug, ct))
        {
            return TypedResults.Problem("A category with this name or slug already exists.", statusCode: StatusCodes.Status409Conflict);
        }

        var category = new Category { Name = name, Slug = slug, Description = request.Description?.Trim() };
        db.Categories.Add(category);
        await db.SaveChangesAsync(ct);
        return TypedResults.Created($"/api/categories/{category.Id}", CategoryResponse.From(category));
    }

    private static async Task<Ok<PagedResult<ProductResponse>>> SearchProducts(
        CatalogDbContext db, ClaimsPrincipal user, string? search, Guid? categoryId, bool? includeInactive,
        int? page, int? pageSize, CancellationToken ct)
    {
        var query = db.Products.AsNoTracking();

        // Only admins can see deactivated products
        if (!(includeInactive == true && user.IsAdmin()))
        {
            query = query.Where(p => p.IsActive);
        }

        if (categoryId is { } category)
        {
            query = query.Where(p => p.CategoryId == category);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(p => p.Name.Contains(term) || p.Sku.Contains(term) || (p.Brand != null && p.Brand.Contains(term)));
        }

        var result = await query
            .OrderBy(p => p.Name)
            .Select(ToResponse)
            .ToPagedResultAsync(PageRequest.From(page, pageSize), ct);
        return TypedResults.Ok(result);
    }

    private static async Task<Results<Ok<ProductResponse>, NotFound>> GetProduct(Guid id, ClaimsPrincipal user, CatalogDbContext db, CancellationToken ct)
    {
        var product = await db.Products.AsNoTracking().Where(p => p.Id == id).Select(ToResponse).SingleOrDefaultAsync(ct);
        return product is null || (!product.IsActive && !user.IsAdmin())
            ? TypedResults.NotFound()
            : TypedResults.Ok(product);
    }

    private static async Task<Results<Created<ProductResponse>, ValidationProblem, ProblemHttpResult>> CreateProduct(
        ProductRequest request, CatalogDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (!await db.Categories.AnyAsync(c => c.Id == request.CategoryId, ct))
        {
            return UnknownCategory();
        }

        var sku = request.Sku.Trim().ToUpperInvariant();
        if (await db.Products.AnyAsync(p => p.Sku == sku, ct))
        {
            return TypedResults.Problem($"A product with SKU '{sku}' already exists.", statusCode: StatusCodes.Status409Conflict);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var product = new Product { CreatedAtUtc = now, UpdatedAtUtc = now };
        request.ApplyTo(product);
        db.Products.Add(product);
        await db.SaveChangesAsync(ct);

        var created = await db.Products.AsNoTracking().Where(p => p.Id == product.Id).Select(ToResponse).SingleAsync(ct);
        return TypedResults.Created($"/api/products/{product.Id}", created);
    }

    private static async Task<Results<Ok<ProductResponse>, NotFound, ValidationProblem, ProblemHttpResult>> UpdateProduct(
        Guid id, ProductRequest request, CatalogDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var product = await db.Products.SingleOrDefaultAsync(p => p.Id == id, ct);
        if (product is null)
        {
            return TypedResults.NotFound();
        }

        if (!await db.Categories.AnyAsync(c => c.Id == request.CategoryId, ct))
        {
            return UnknownCategory();
        }

        var sku = request.Sku.Trim().ToUpperInvariant();
        if (await db.Products.AnyAsync(p => p.Sku == sku && p.Id != id, ct))
        {
            return TypedResults.Problem($"A product with SKU '{sku}' already exists.", statusCode: StatusCodes.Status409Conflict);
        }

        request.ApplyTo(product);
        product.UpdatedAtUtc = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);

        return TypedResults.Ok(await db.Products.AsNoTracking().Where(p => p.Id == id).Select(ToResponse).SingleAsync(ct));
    }

    /// <summary>Soft delete: orders, carts and reviews keep referring to the product id.</summary>
    private static async Task<Results<NoContent, NotFound>> DeactivateProduct(Guid id, CatalogDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var product = await db.Products.SingleOrDefaultAsync(p => p.Id == id, ct);
        if (product is null)
        {
            return TypedResults.NotFound();
        }

        product.IsActive = false;
        product.UpdatedAtUtc = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static ValidationProblem UnknownCategory() =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["CategoryId"] = ["Category does not exist."] });

    private static readonly System.Linq.Expressions.Expression<Func<Product, ProductResponse>> ToResponse = p =>
        new ProductResponse(p.Id, p.Sku, p.Name, p.Description, p.CategoryId, p.Category!.Name,
            p.Brand, p.ImageUrl, p.IsActive, p.CreatedAtUtc, p.UpdatedAtUtc);
}
