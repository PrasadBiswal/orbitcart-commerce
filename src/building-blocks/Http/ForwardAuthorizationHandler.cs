using Microsoft.AspNetCore.Http;

namespace Orbitcart.BuildingBlocks;

/// <summary>
/// Passes the caller's bearer token on to downstream services, so every service authorizes
/// the same end user (e.g. order-api reads the user's cart from cart-api).
/// </summary>
public sealed class ForwardAuthorizationHandler(IHttpContextAccessor accessor) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var authorization = accessor.HttpContext?.Request.Headers.Authorization.ToString();
        if (!string.IsNullOrEmpty(authorization) && request.Headers.Authorization is null)
        {
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        }

        return base.SendAsync(request, cancellationToken);
    }
}
