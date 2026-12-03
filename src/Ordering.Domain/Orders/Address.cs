using Ordering.Domain.SharedKernel;

namespace Ordering.Domain.Orders;

/// <summary>Value object: immutable, compared by value, valid by construction.</summary>
public sealed record Address
{
    public string City { get; }
    public string District { get; }
    public string Street { get; }
    public string PostalCode { get; }

    private Address(string city, string district, string street, string postalCode)
    {
        City = city;
        District = district;
        Street = street;
        PostalCode = postalCode;
    }

    public static Address Create(string city, string district, string street, string postalCode)
    {
        if (string.IsNullOrWhiteSpace(city) || string.IsNullOrWhiteSpace(district) || string.IsNullOrWhiteSpace(street))
            throw new DomainException("address.incomplete", "City, district and street are required.");
        if (postalCode is not { Length: 5 } || !postalCode.All(char.IsAsciiDigit))
            throw new DomainException("address.postal_code", "Postal code must be 5 digits.");

        return new Address(city.Trim(), district.Trim(), street.Trim(), postalCode);
    }
}
