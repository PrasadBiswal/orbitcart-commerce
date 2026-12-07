using Orbitcart.Customer.Api.Contracts;

namespace Orbitcart.Customer.Api.Tests;

public sealed class CustomerApiTests(ServiceApiFactory<Program> factory) : IClassFixture<ServiceApiFactory<Program>>
{
    private static object Address(string label, bool isDefault = false) => new
    {
        label,
        recipientName = "Jane Citizen",
        line1 = "1 George St",
        city = "Sydney",
        state = "NSW",
        postalCode = "2000",
        country = "au",
        isDefault,
    };

    private async Task<HttpClient> CustomerWithProfileAsync()
    {
        var client = factory.CreateClientAs(Guid.NewGuid());
        var put = await client.PutJsonAsync("/api/customers/me", new { firstName = "Jane", lastName = "Citizen", phone = "+61400000000" });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        return client;
    }

    [Fact]
    public async Task Requires_authentication()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/customers/me")).StatusCode);
    }

    [Fact]
    public async Task Profile_is_404_until_created_then_returned()
    {
        var client = factory.CreateClientAs(Guid.NewGuid());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/customers/me")).StatusCode);

        await client.PutJsonAsync("/api/customers/me", new { firstName = "Jane", lastName = "Citizen" });
        var me = await (await client.GetAsync("/api/customers/me")).ReadAsAsync<CustomerResponse>();

        Assert.Equal("Jane", me.FirstName);
        Assert.EndsWith("@test.local", me.Email);
    }

    [Fact]
    public async Task Adding_address_without_profile_is_rejected()
    {
        var client = factory.CreateClientAs(Guid.NewGuid());
        var response = await client.PostJsonAsync("/api/customers/me/addresses", Address("Home"));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task First_address_becomes_default_and_new_default_replaces_it()
    {
        var client = await CustomerWithProfileAsync();

        var home = await (await client.PostJsonAsync("/api/customers/me/addresses", Address("Home"))).ReadAsAsync<AddressResponse>();
        Assert.True(home.IsDefault);
        Assert.Equal("AU", home.Country);

        var work = await (await client.PostJsonAsync("/api/customers/me/addresses", Address("Work", isDefault: true))).ReadAsAsync<AddressResponse>();
        var all = await (await client.GetAsync("/api/customers/me/addresses")).ReadAsAsync<List<AddressResponse>>();

        Assert.Single(all, a => a.IsDefault);
        Assert.True(all.Single(a => a.Id == work.Id).IsDefault);
    }

    [Fact]
    public async Task Deleting_default_address_promotes_another()
    {
        var client = await CustomerWithProfileAsync();
        var home = await (await client.PostJsonAsync("/api/customers/me/addresses", Address("Home"))).ReadAsAsync<AddressResponse>();
        await client.PostJsonAsync("/api/customers/me/addresses", Address("Work"));

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/customers/me/addresses/{home.Id}")).StatusCode);

        var remaining = await (await client.GetAsync("/api/customers/me/addresses")).ReadAsAsync<List<AddressResponse>>();
        Assert.Single(remaining);
        Assert.True(remaining[0].IsDefault);
    }

    [Fact]
    public async Task Invalid_address_returns_400()
    {
        var client = await CustomerWithProfileAsync();
        var response = await client.PostJsonAsync("/api/customers/me/addresses", new { label = "Home", country = "Australia" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Admin_can_read_any_customer_but_customer_cannot()
    {
        var owner = Guid.NewGuid();
        await factory.CreateClientAs(owner).PutJsonAsync("/api/customers/me", new { firstName = "A", lastName = "B" });

        Assert.Equal(HttpStatusCode.Forbidden, (await factory.CreateClientAs(Guid.NewGuid()).GetAsync($"/api/customers/{owner}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateAdminClient().GetAsync($"/api/customers/{owner}")).StatusCode);
    }
}
