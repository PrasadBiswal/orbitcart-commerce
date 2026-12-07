using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace Orbitcart.BuildingBlocks.Errors;

/// <summary>
/// Maps known infrastructure failures to meaningful status codes instead of a generic 500:
/// a downstream service down → 503, an optimistic-concurrency conflict → 409.
/// </summary>
public sealed class DependencyExceptionHandler(IProblemDetailsService problemDetails, ILogger<DependencyExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, title) = exception switch
        {
            HttpRequestException or BrokenCircuitException or TimeoutRejectedException =>
                (StatusCodes.Status503ServiceUnavailable, "A dependent service is unavailable. Please retry."),
            DbUpdateConcurrencyException =>
                (StatusCodes.Status409Conflict, "The resource was changed by another request. Please retry."),
            _ => (0, string.Empty),
        };

        if (status == 0)
        {
            return false; // let the default handler return a 500
        }

        logger.LogWarning(exception, "Request failed with {StatusCode}: {Title}", status, title);
        httpContext.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = { Status = status, Title = title },
        });
    }
}
