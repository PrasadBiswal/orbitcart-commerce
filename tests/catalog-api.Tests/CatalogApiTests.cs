using Orbitcart.BuildingBlocks.Paging;
using Orbitcart.Catalog.Api.Contracts;
using Orbitcart.Catalog.Api.Domain;

namespace Orbitcart.Catalog.Api.Tests;

public sealed class CatalogApiTests(ServiceApiFactory<Program> factory) : IClassFixture<ServiceApiFactory<Program>>
{
    private readonly HttpClient _admin = factory.CreateAdminClient();
    private readonly HttpClient _anonymous = factory.CreateClient();

    private async Task<CategoryResponse> CreateCategoryAsync(string? name = null)
    {
        var response = await _admin.PostJsonAsync("/api/categories", new { name = name ?? $"Category {Guid.NewGuid():N}" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadAsAsync<CategoryResponse>();
    }

    private async Task<ProductResponse> CreateProductAsync(Guid categoryId, string name = "Trail Shoe")
    {
        var response = await _admin.PostJsonAsync("/api/products", new
        {
            sku = $"sku-{Guid.NewGuid():N}"[..20],
            name,
            categoryId,
            brand = "Orbit",
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadAsAsync<ProductResponse>();
    }

    [Theory]
    [InlineData("Home & Kitchen", "home-kitchen")]
    [InlineData("  Sports  ", "sports")]
    [InlineData("TV/Audio 4K", "tv-audio-4k")]
    public void Slug_is_url_friendly(string name, string expected) => Assert.Equal(expected, Category.ToSlug(name));

    [Fact]
    public async Task Admin_creates_category_and_product_and_anyone_can_read_it()
    {
        var category = await CreateCategoryAsync();
        var product = await CreateProductAsync(category.Id);

        Assert.StartsWith("SKU-", product.Sku); // normalised to upper case
        Assert.Equal(category.Name, product.CategoryName);

        var read = await _anonymous.GetAsync($"/api/products/{product.Id}");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
    }

    [Fact]
    public async Task Customers_cannot_create_products()
    {
        var customer = factory.CreateClientAs(Guid.NewGuid());
        var response = await customer.PostJsonAsync("/api/products", new { sku = "X-1", name = "X", categoryId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Duplicate_category_and_sku_return_409()
    {
        var category = await CreateCategoryAsync();
        Assert.Equal(HttpStatusCode.Conflict, (await _admin.PostJsonAsync("/api/categories", new { name = category.Name })).StatusCode);

        var product = await CreateProductAsync(category.Id);
        var duplicate = await _admin.PostJsonAsync("/api/products", new { sku = product.Sku, name = "Other", categoryId = category.Id });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
    }

    [Fact]
    public async Task Unknown_category_returns_400()
    {
        var response = await _admin.PostJsonAsync("/api/products", new { sku = "SKU-UNKNOWN", name = "X", categoryId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Search_filters_by_category_and_term()
    {
        var category = await CreateCategoryAsync();
        await CreateProductAsync(category.Id, "Blue Kettle");
        await CreateProductAsync(category.Id, "Red Toaster");

        var page = await (await _anonymous.GetAsync($"/api/products?categoryId={category.Id}&search=Kettle")).ReadAsAsync<PagedResult<ProductResponse>>();

        Assert.Equal(1, page.TotalCount);
        Assert.Equal("Blue Kettle", page.Items[0].Name);
    }

    [Fact]
    public async Task Deactivated_product_is_hidden_from_customers_but_visible_to_admin()
    {
        var category = await CreateCategoryAsync();
        var product = await CreateProductAsync(category.Id);

        Assert.Equal(HttpStatusCode.NoContent, (await _admin.DeleteAsync($"/api/products/{product.Id}")).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await _anonymous.GetAsync($"/api/products/{product.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _admin.GetAsync($"/api/products/{product.Id}")).StatusCode);
    }
}
