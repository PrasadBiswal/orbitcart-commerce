using System.ComponentModel.DataAnnotations;
using Orbitcart.BuildingBlocks.Validation;
using Orbitcart.Catalog.Api.Domain;

namespace Orbitcart.Catalog.Api.Contracts;

public sealed record CreateCategoryRequest
{
    [Required, MaxLength(100)]
    public string Name { get; init; } = string.Empty;

    [MaxLength(120), RegularExpression("^[a-z0-9]+(-[a-z0-9]+)*$", ErrorMessage = "Slug may contain lowercase letters, digits and dashes.")]
    public string? Slug { get; init; }

    [MaxLength(500)]
    public string? Description { get; init; }
}

public sealed record CategoryResponse(Guid Id, string Name, string Slug, string? Description)
{
    public static CategoryResponse From(Category c) => new(c.Id, c.Name, c.Slug, c.Description);
}

public sealed record ProductRequest
{
    [Required, MaxLength(64), RegularExpression("^[A-Za-z0-9-]+$", ErrorMessage = "SKU may contain letters, digits and dashes.")]
    public string Sku { get; init; } = string.Empty;

    [Required, MaxLength(200)]
    public string Name { get; init; } = string.Empty;

    [MaxLength(4000)]
    public string? Description { get; init; }

    [NotEmptyGuid]
    public Guid CategoryId { get; init; }

    [MaxLength(100)]
    public string? Brand { get; init; }

    [Url, MaxLength(500)]
    public string? ImageUrl { get; init; }

    public bool IsActive { get; init; } = true;

    public void ApplyTo(Product product)
    {
        product.Sku = Sku.Trim().ToUpperInvariant();
        product.Name = Name.Trim();
        product.Description = Description?.Trim();
        product.CategoryId = CategoryId;
        product.Brand = Brand?.Trim();
        product.ImageUrl = ImageUrl;
        product.IsActive = IsActive;
    }
}

public sealed record ProductResponse(
    Guid Id, string Sku, string Name, string? Description, Guid CategoryId, string CategoryName,
    string? Brand, string? ImageUrl, bool IsActive, DateTime CreatedAtUtc, DateTime UpdatedAtUtc);
