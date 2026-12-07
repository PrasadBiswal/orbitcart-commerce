using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Orbitcart.BuildingBlocks.Auth;
using Orbitcart.BuildingBlocks.Paging;
using Orbitcart.BuildingBlocks.Validation;
using Orbitcart.Review.Api.Contracts;
using Orbitcart.Review.Api.Data;
using Orbitcart.Review.Api.Domain;

namespace Orbitcart.Review.Api.Endpoints;

public static class ReviewEndpoints
{
    public static IEndpointRouteBuilder MapReviewEndpoints(this IEndpointRouteBuilder app)
    {
        var byProduct = app.MapGroup("/api/products/{productId:guid}").WithTags("Reviews");
        byProduct.MapGet("/reviews", ListForProduct);
        byProduct.MapGet("/rating", GetRating);
        byProduct.MapPost("/reviews", Create).WithValidation<ReviewRequest>().RequireAuthorization();

        var reviews = app.MapGroup("/api/reviews").WithTags("Reviews").RequireAuthorization();
        reviews.MapPut("/{id:guid}", Update).WithValidation<ReviewRequest>();
        reviews.MapDelete("/{id:guid}", Delete);
        reviews.MapPut("/{id:guid}/status", SetStatus).WithValidation<SetReviewStatusRequest>().RequireAuthorization(Policies.Admin);
        return app;
    }

    private static async Task<Ok<PagedResult<ReviewResponse>>> ListForProduct(
        Guid productId, ReviewDbContext db, int? page, int? pageSize, CancellationToken ct)
    {
        var result = await db.Reviews.AsNoTracking()
            .Where(r => r.ProductId == productId && r.Status == ReviewStatus.Published)
            .OrderByDescending(r => r.CreatedAtUtc)
            .Select(r => new ReviewResponse(r.Id, r.ProductId, r.CustomerId, r.AuthorName, r.Rating, r.Title, r.Comment,
                r.Status, r.CreatedAtUtc, r.UpdatedAtUtc))
            .ToPagedResultAsync(PageRequest.From(page, pageSize), ct);
        return TypedResults.Ok(result);
    }

    private static async Task<Ok<RatingSummary>> GetRating(Guid productId, ReviewDbContext db, CancellationToken ct)
    {
        // Aggregated in SQL: one row per star value
        var counts = await db.Reviews.AsNoTracking()
            .Where(r => r.ProductId == productId && r.Status == ReviewStatus.Published)
            .GroupBy(r => r.Rating)
            .Select(g => new { Rating = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var distribution = Enumerable.Range(1, 5).ToDictionary(star => star, star => counts.SingleOrDefault(c => c.Rating == star)?.Count ?? 0);
        var total = distribution.Values.Sum();
        var average = total == 0 ? 0m : Math.Round((decimal)distribution.Sum(d => d.Key * d.Value) / total, 2);
        return TypedResults.Ok(new RatingSummary(productId, average, total, distribution));
    }

    private static async Task<Results<Created<ReviewResponse>, ProblemHttpResult>> Create(
        Guid productId, ReviewRequest request, ClaimsPrincipal user, ReviewDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var customerId = user.GetUserId();
        if (await db.Reviews.AnyAsync(r => r.ProductId == productId && r.CustomerId == customerId, ct))
        {
            return TypedResults.Problem("You have already reviewed this product. Edit your existing review instead.",
                statusCode: StatusCodes.Status409Conflict);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var review = new Domain.Review
        {
            ProductId = productId,
            CustomerId = customerId,
            AuthorName = user.GetDisplayName() ?? "Orbitcart customer",
            Rating = request.Rating,
            Title = request.Title.Trim(),
            Comment = request.Comment?.Trim(),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
        db.Reviews.Add(review);
        await db.SaveChangesAsync(ct);
        return TypedResults.Created($"/api/reviews/{review.Id}", ReviewResponse.From(review));
    }

    private static async Task<Results<Ok<ReviewResponse>, NotFound, ForbidHttpResult>> Update(
        Guid id, ReviewRequest request, ClaimsPrincipal user, ReviewDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var review = await db.Reviews.SingleOrDefaultAsync(r => r.Id == id, ct);
        if (review is null)
        {
            return TypedResults.NotFound();
        }

        if (review.CustomerId != user.GetUserId())
        {
            return TypedResults.Forbid();
        }

        review.Rating = request.Rating;
        review.Title = request.Title.Trim();
        review.Comment = request.Comment?.Trim();
        review.UpdatedAtUtc = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(ReviewResponse.From(review));
    }

    private static async Task<Results<NoContent, NotFound, ForbidHttpResult>> Delete(Guid id, ClaimsPrincipal user, ReviewDbContext db, CancellationToken ct)
    {
        var review = await db.Reviews.SingleOrDefaultAsync(r => r.Id == id, ct);
        if (review is null)
        {
            return TypedResults.NotFound();
        }

        if (!user.CanAccess(review.CustomerId))
        {
            return TypedResults.Forbid();
        }

        db.Reviews.Remove(review);
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<ReviewResponse>, NotFound>> SetStatus(
        Guid id, SetReviewStatusRequest request, ReviewDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var review = await db.Reviews.SingleOrDefaultAsync(r => r.Id == id, ct);
        if (review is null)
        {
            return TypedResults.NotFound();
        }

        review.Status = request.Status;
        review.UpdatedAtUtc = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(ReviewResponse.From(review));
    }
}
