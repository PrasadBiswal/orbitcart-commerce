using System.ComponentModel.DataAnnotations;
using Orbitcart.Review.Api.Domain;

namespace Orbitcart.Review.Api.Contracts;

public sealed record ReviewRequest
{
    [Range(1, 5)]
    public int Rating { get; init; }

    [Required, MinLength(3), MaxLength(120)]
    public string Title { get; init; } = string.Empty;

    [MaxLength(2000)]
    public string? Comment { get; init; }
}

public sealed record SetReviewStatusRequest
{
    public ReviewStatus Status { get; init; }
}

public sealed record ReviewResponse(
    Guid Id, Guid ProductId, Guid CustomerId, string AuthorName, int Rating, string Title, string? Comment,
    ReviewStatus Status, DateTime CreatedAtUtc, DateTime UpdatedAtUtc)
{
    public static ReviewResponse From(Domain.Review r) =>
        new(r.Id, r.ProductId, r.CustomerId, r.AuthorName, r.Rating, r.Title, r.Comment, r.Status, r.CreatedAtUtc, r.UpdatedAtUtc);
}

/// <summary>Average and star distribution of published reviews (keys "1".."5").</summary>
public sealed record RatingSummary(Guid ProductId, decimal Average, int Count, IReadOnlyDictionary<int, int> Distribution);
