using System.ComponentModel.DataAnnotations;
using Orbitcart.Customer.Api.Domain;

namespace Orbitcart.Customer.Api.Contracts;

public sealed record UpsertProfileRequest
{
    [Required, MaxLength(100)]
    public string FirstName { get; init; } = string.Empty;

    [Required, MaxLength(100)]
    public string LastName { get; init; } = string.Empty;

    [Phone, MaxLength(30)]
    public string? Phone { get; init; }
}

public sealed record AddressRequest
{
    [Required, MaxLength(50)]
    public string Label { get; init; } = string.Empty;

    [Required, MaxLength(200)]
    public string RecipientName { get; init; } = string.Empty;

    [Required, MaxLength(200)]
    public string Line1 { get; init; } = string.Empty;

    [MaxLength(200)]
    public string? Line2 { get; init; }

    [Required, MaxLength(100)]
    public string City { get; init; } = string.Empty;

    [Required, MaxLength(100)]
    public string State { get; init; } = string.Empty;

    [Required, MaxLength(20)]
    public string PostalCode { get; init; } = string.Empty;

    [Required, RegularExpression("^[A-Za-z]{2}$", ErrorMessage = "Country must be a 2-letter ISO code.")]
    public string Country { get; init; } = string.Empty;

    public bool IsDefault { get; init; }

    public void ApplyTo(Address address)
    {
        address.Label = Label.Trim();
        address.RecipientName = RecipientName.Trim();
        address.Line1 = Line1.Trim();
        address.Line2 = string.IsNullOrWhiteSpace(Line2) ? null : Line2.Trim();
        address.City = City.Trim();
        address.State = State.Trim();
        address.PostalCode = PostalCode.Trim();
        address.Country = Country.ToUpperInvariant();
    }
}

public sealed record AddressResponse(
    Guid Id, string Label, string RecipientName, string Line1, string? Line2,
    string City, string State, string PostalCode, string Country, bool IsDefault)
{
    public static AddressResponse From(Address a) =>
        new(a.Id, a.Label, a.RecipientName, a.Line1, a.Line2, a.City, a.State, a.PostalCode, a.Country, a.IsDefault);
}

public sealed record CustomerResponse(
    Guid Id, string Email, string FirstName, string LastName, string? Phone,
    DateTime CreatedAtUtc, DateTime UpdatedAtUtc, IReadOnlyList<AddressResponse> Addresses)
{
    public static CustomerResponse From(Domain.Customer c) =>
        new(c.Id, c.Email, c.FirstName, c.LastName, c.Phone, c.CreatedAtUtc, c.UpdatedAtUtc,
            c.Addresses.OrderByDescending(a => a.IsDefault).ThenBy(a => a.Label).Select(AddressResponse.From).ToList());
}
