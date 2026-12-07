namespace Orbitcart.Review.Api.Domain;

public enum ReviewStatus
{
    Published,
    Hidden,
}

/// <summary>One review per customer per product. Hidden reviews (moderated) are excluded from listings and ratings.</summary>
public sealed class Review
{
    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    public Guid CustomerId { get; set; }
    public string AuthorName { get; set; } = string.Empty;
    public int Rating { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Comment { get; set; }
    public ReviewStatus Status { get; set; } = ReviewStatus.Published;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}
