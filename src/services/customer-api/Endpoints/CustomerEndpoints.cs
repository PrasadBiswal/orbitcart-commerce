using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Orbitcart.BuildingBlocks.Auth;
using Orbitcart.BuildingBlocks.Validation;
using Orbitcart.Customer.Api.Contracts;
using Orbitcart.Customer.Api.Data;
using Orbitcart.Customer.Api.Domain;

namespace Orbitcart.Customer.Api.Endpoints;

public static class CustomerEndpoints
{
    public static IEndpointRouteBuilder MapCustomerEndpoints(this IEndpointRouteBuilder app)
    {
        var customers = app.MapGroup("/api/customers").WithTags("Customers").RequireAuthorization();

        customers.MapGet("/me", GetMe);
        customers.MapPut("/me", UpsertMe).WithValidation<UpsertProfileRequest>();
        customers.MapGet("/{id:guid}", GetById).RequireAuthorization(Policies.Admin);

        var addresses = customers.MapGroup("/me/addresses").WithTags("Addresses");
        addresses.MapGet("/", ListAddresses);
        addresses.MapPost("/", AddAddress).WithValidation<AddressRequest>();
        addresses.MapPut("/{addressId:guid}", UpdateAddress).WithValidation<AddressRequest>();
        addresses.MapDelete("/{addressId:guid}", DeleteAddress);

        return app;
    }

    private static Task<Domain.Customer?> LoadAsync(CustomerDbContext db, Guid id, CancellationToken ct) =>
        db.Customers.Include(c => c.Addresses).SingleOrDefaultAsync(c => c.Id == id, ct);

    private static async Task<Results<Ok<CustomerResponse>, NotFound>> GetMe(ClaimsPrincipal user, CustomerDbContext db, CancellationToken ct)
    {
        var customer = await LoadAsync(db, user.GetUserId(), ct);
        return customer is null ? TypedResults.NotFound() : TypedResults.Ok(CustomerResponse.From(customer));
    }

    private static async Task<Results<Ok<CustomerResponse>, NotFound>> GetById(Guid id, CustomerDbContext db, CancellationToken ct)
    {
        var customer = await LoadAsync(db, id, ct);
        return customer is null ? TypedResults.NotFound() : TypedResults.Ok(CustomerResponse.From(customer));
    }

    private static async Task<Ok<CustomerResponse>> UpsertMe(
        UpsertProfileRequest request, ClaimsPrincipal user, CustomerDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var customer = await LoadAsync(db, user.GetUserId(), ct);
        if (customer is null)
        {
            customer = new Domain.Customer { Id = user.GetUserId(), CreatedAtUtc = now };
            db.Customers.Add(customer);
        }

        customer.Email = user.GetEmail() ?? customer.Email;
        customer.FirstName = request.FirstName.Trim();
        customer.LastName = request.LastName.Trim();
        customer.Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim();
        customer.UpdatedAtUtc = now;

        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(CustomerResponse.From(customer));
    }

    private static async Task<Results<Ok<List<AddressResponse>>, NotFound>> ListAddresses(ClaimsPrincipal user, CustomerDbContext db, CancellationToken ct)
    {
        var customer = await LoadAsync(db, user.GetUserId(), ct);
        return customer is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(CustomerResponse.From(customer).Addresses.ToList());
    }

    private static async Task<Results<Created<AddressResponse>, ProblemHttpResult>> AddAddress(
        AddressRequest request, ClaimsPrincipal user, CustomerDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var customer = await LoadAsync(db, user.GetUserId(), ct);
        if (customer is null)
        {
            return TypedResults.Problem("Create your profile first (PUT /api/customers/me).", statusCode: StatusCodes.Status409Conflict);
        }

        if (customer.Addresses.Count >= Domain.Customer.MaxAddresses)
        {
            return TypedResults.Problem($"A customer can have at most {Domain.Customer.MaxAddresses} addresses.",
                statusCode: StatusCodes.Status409Conflict);
        }

        var address = new Address { CustomerId = customer.Id };
        request.ApplyTo(address);
        customer.Addresses.Add(address);
        customer.EnsureSingleDefault(request.IsDefault || customer.Addresses.Count == 1 ? address : null);
        customer.UpdatedAtUtc = clock.GetUtcNow().UtcDateTime;

        await db.SaveChangesAsync(ct);
        return TypedResults.Created($"/api/customers/me/addresses/{address.Id}", AddressResponse.From(address));
    }

    private static async Task<Results<Ok<AddressResponse>, NotFound>> UpdateAddress(
        Guid addressId, AddressRequest request, ClaimsPrincipal user, CustomerDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var customer = await LoadAsync(db, user.GetUserId(), ct);
        var address = customer?.Addresses.SingleOrDefault(a => a.Id == addressId);
        if (customer is null || address is null)
        {
            return TypedResults.NotFound();
        }

        request.ApplyTo(address);
        customer.EnsureSingleDefault(request.IsDefault ? address : null);
        customer.UpdatedAtUtc = clock.GetUtcNow().UtcDateTime;

        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(AddressResponse.From(address));
    }

    private static async Task<Results<NoContent, NotFound>> DeleteAddress(
        Guid addressId, ClaimsPrincipal user, CustomerDbContext db, CancellationToken ct)
    {
        var customer = await LoadAsync(db, user.GetUserId(), ct);
        var address = customer?.Addresses.SingleOrDefault(a => a.Id == addressId);
        if (customer is null || address is null)
        {
            return TypedResults.NotFound();
        }

        customer.Addresses.Remove(address);
        db.Addresses.Remove(address);
        customer.EnsureSingleDefault();

        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }
}
