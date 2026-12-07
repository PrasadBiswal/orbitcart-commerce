using Orbitcart.BuildingBlocks.Paging;
using Orbitcart.Review.Api.Contracts;

namespace Orbitcart.Review.Api.Tests;

public sealed class ReviewApiTests(ServiceApiFactory<Program> factory) : IClassFixture<ServiceApiFactory<Program>>
{
    private readonly Guid _productId = Guid.NewGuid();

    private async Task<ReviewResponse> ReviewAsync(HttpClient client, int rating, string title = "Great product")
    {
        var response = await client.PostJsonAsync($"/api/products/{_productId}/reviews", new { rating, title, comment = "Would buy again" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadAsAsync<ReviewResponse>();
    }

    [Fact]
    public async Task Rating_summary_averages_published_reviews()
    {
        await ReviewAsync(factory.CreateClientAs(Guid.NewGuid()), 5);
        await ReviewAsync(factory.CreateClientAs(Guid.NewGuid()), 4);
        await ReviewAsync(factory.CreateClientAs(Guid.NewGuid()), 2);

        var summary = await (await factory.CreateClient().GetAsync($"/api/products/{_productId}/rating")).ReadAsAsync<RatingSummary>();

        Assert.Equal(3, summary.Count);
        Assert.Equal(3.67m, summary.Average);
        Assert.Equal(1, summary.Distribution[5]);
        Assert.Equal(0, summary.Distribution[1]);
    }

    [Fact]
    public async Task A_customer_can_review_a_product_only_once()
    {
        var client = factory.CreateClientAs(Guid.NewGuid());
        await ReviewAsync(client, 5);

        var again = await client.PostJsonAsync($"/api/products/{_productId}/reviews", new { rating = 1, title = "Changed my mind" });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task Only_the_author_can_edit_and_author_or_admin_can_delete()
    {
        var author = factory.CreateClientAs(Guid.NewGuid());
        var review = await ReviewAsync(author, 3);
        var stranger = factory.CreateClientAs(Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.PutJsonAsync($"/api/reviews/{review.Id}", new { rating = 1, title = "Hacked" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await author.PutJsonAsync($"/api/reviews/{review.Id}", new { rating = 4, title = "Better than expected" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.DeleteAsync($"/api/reviews/{review.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await factory.CreateAdminClient().DeleteAsync($"/api/reviews/{review.Id}")).StatusCode);
    }

    [Fact]
    public async Task Hidden_reviews_disappear_from_listing_and_rating()
    {
        var review = await ReviewAsync(factory.CreateClientAs(Guid.NewGuid()), 1, "Spam spam spam");

        var hide = await factory.CreateAdminClient().PutJsonAsync($"/api/reviews/{review.Id}/status", new { status = "Hidden" });
        Assert.Equal(HttpStatusCode.OK, hide.StatusCode);

        var list = await (await factory.CreateClient().GetAsync($"/api/products/{_productId}/reviews")).ReadAsAsync<PagedResult<ReviewResponse>>();
        Assert.DoesNotContain(list.Items, r => r.Id == review.Id);
    }

    [Theory]
    [InlineData(0, "Valid title")]
    [InlineData(6, "Valid title")]
    [InlineData(5, "no")]
    public async Task Invalid_review_returns_400(int rating, string title)
    {
        var response = await factory.CreateClientAs(Guid.NewGuid()).PostJsonAsync($"/api/products/{_productId}/reviews", new { rating, title });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Writing_a_review_requires_login()
    {
        var response = await factory.CreateClient().PostJsonAsync($"/api/products/{_productId}/reviews", new { rating = 5, title = "Anonymous" });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
