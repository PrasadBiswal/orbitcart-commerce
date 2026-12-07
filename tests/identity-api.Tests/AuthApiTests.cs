using System.Net.Http.Headers;
using Orbitcart.Identity.Api.Contracts;

namespace Orbitcart.Identity.Api.Tests;

public sealed class AuthApiTests : IClassFixture<ServiceApiFactory<Program>>
{
    private const string Password = "Passw0rd!";
    private readonly ServiceApiFactory<Program> _factory;
    private readonly HttpClient _client;

    public AuthApiTests(ServiceApiFactory<Program> factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private static string NewEmail() => $"user-{Guid.NewGuid():N}@test.local";

    private async Task<TokenResponse> RegisterAndLoginAsync(string email)
    {
        var register = await _client.PostJsonAsync("/api/auth/register", new { email, password = Password, displayName = "Jane" });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        var login = await _client.PostJsonAsync("/api/auth/login", new { email, password = Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return await login.ReadAsAsync<TokenResponse>();
    }

    [Fact]
    public async Task Health_endpoints_respond()
    {
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/health/live")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/health/ready")).StatusCode);
    }

    [Fact]
    public async Task Register_then_login_returns_token_that_works_on_me()
    {
        var email = NewEmail();
        var tokens = await RegisterAndLoginAsync(email);

        Assert.Equal("Bearer", tokens.TokenType);
        Assert.False(string.IsNullOrWhiteSpace(tokens.RefreshToken));

        var request = new HttpRequestMessage(HttpMethod.Get, "/api/users/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        var me = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var user = await me.ReadAsAsync<UserResponse>();
        Assert.Equal(email, user.Email);
        Assert.Equal("customer", user.Role);
    }

    [Fact]
    public async Task Register_with_existing_email_returns_409()
    {
        var email = NewEmail();
        await RegisterAndLoginAsync(email);

        var again = await _client.PostJsonAsync("/api/auth/register", new { email = email.ToUpperInvariant(), password = Password, displayName = "Copy" });

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Theory]
    [InlineData("not-an-email", "Passw0rd!")]
    [InlineData("valid@test.local", "short1")]
    [InlineData("valid@test.local", "noDigitsHere")]
    public async Task Register_with_invalid_input_returns_400(string email, string password)
    {
        var response = await _client.PostJsonAsync("/api/auth/register", new { email, password, displayName = "X" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Wrong_password_returns_401_and_five_failures_lock_the_account()
    {
        var email = NewEmail();
        await RegisterAndLoginAsync(email);

        for (var i = 0; i < 5; i++)
        {
            var wrong = await _client.PostJsonAsync("/api/auth/login", new { email, password = "Wrong-pass1" });
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        }

        // Even the correct password is refused while locked
        var locked = await _client.PostJsonAsync("/api/auth/login", new { email, password = Password });
        Assert.Equal(HttpStatusCode.Locked, locked.StatusCode);
    }

    [Fact]
    public async Task Refresh_rotates_token_and_old_token_cannot_be_reused()
    {
        var tokens = await RegisterAndLoginAsync(NewEmail());

        var first = await _client.PostJsonAsync("/api/auth/refresh", new { refreshToken = tokens.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var rotated = await first.ReadAsAsync<TokenResponse>();
        Assert.NotEqual(tokens.RefreshToken, rotated.RefreshToken);

        var replay = await _client.PostJsonAsync("/api/auth/refresh", new { refreshToken = tokens.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);

        // Replaying a revoked token revokes the whole family, so the rotated token is dead too
        var afterReplay = await _client.PostJsonAsync("/api/auth/refresh", new { refreshToken = rotated.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, afterReplay.StatusCode);
    }

    [Fact]
    public async Task Me_without_token_returns_401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/users/me")).StatusCode);
    }

    [Fact]
    public async Task Listing_users_requires_admin()
    {
        var customer = _factory.CreateClientAs(Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/users")).StatusCode);

        var admin = _factory.CreateAdminClient();
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/users")).StatusCode);
    }
}
