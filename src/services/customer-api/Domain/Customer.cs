namespace Orbitcart.Customer.Api.Domain;

/// <summary>A customer profile. Its Id is the identity-api user id (the JWT "sub"), so no lookup table is needed.</summary>
public sealed class Customer
{
    public const int MaxAddresses = 10;

    public Guid Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }

    public List<Address> Addresses { get; } = [];

    /// <summary>Exactly one default address: the chosen one, or the first remaining one.</summary>
    public void EnsureSingleDefault(Address? preferred = null)
    {
        if (Addresses.Count == 0)
        {
            return;
        }

        var target = preferred ?? Addresses.FirstOrDefault(a => a.IsDefault) ?? Addresses[0];
        foreach (var address in Addresses)
        {
            address.IsDefault = address == target;
        }
    }
}

public sealed class Address
{
    public Guid Id { get; set; }
    public Guid CustomerId { get; set; }
    public string Label { get; set; } = string.Empty;
    public string RecipientName { get; set; } = string.Empty;
    public string Line1 { get; set; } = string.Empty;
    public string? Line2 { get; set; }
    public string City { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public string PostalCode { get; set; } = string.Empty;
    public string Country { get; set; } = string.Empty;
    public bool IsDefault { get; set; }
}
