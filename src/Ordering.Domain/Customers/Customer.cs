using System.Net.Mail;
using Ordering.Domain.SharedKernel;
using TurkishValidators;

namespace Ordering.Domain.Customers;

public readonly record struct CustomerId(Guid Value)
{
    public static CustomerId New() => new(Guid.CreateVersion7());
}

/// <summary>Value object: a T.C. Kimlik No that is guaranteed valid (checked with TurkishValidators).</summary>
public sealed record NationalId
{
    public string Value { get; }

    private NationalId(string value) => Value = value;

    public static NationalId Create(string value)
        => TcKimlikNo.IsValid(value)
            ? new NationalId(value)
            : throw new DomainException("customer.national_id", "T.C. Kimlik No is not valid.");

    /// <summary>Masked for display and logs: 123******01.</summary>
    public string Masked => $"{Value[..3]}******{Value[^2..]}";
}

/// <summary>Value object: a Turkish mobile number, always stored in E.164 format.</summary>
public sealed record PhoneNumber
{
    public string Value { get; }

    private PhoneNumber(string value) => Value = value;

    public static PhoneNumber Create(string value)
        => TurkishPhoneNumber.TryNormalizeMobile(value, out var e164)
            ? new PhoneNumber(e164)
            : throw new DomainException("customer.phone", "Phone must be a Turkish mobile number.");
}

public sealed class Customer : AggregateRoot<CustomerId>
{
    private Customer() { } // EF Core

    public string FullName { get; private set; } = null!;
    public NationalId NationalId { get; private set; } = null!;
    public PhoneNumber Phone { get; private set; } = null!;
    public string Email { get; private set; } = null!;
    public DateTime RegisteredAtUtc { get; private set; }

    public static Customer Register(string fullName, NationalId nationalId, PhoneNumber phone, string email, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(fullName) || fullName.Trim().Length < 3)
            throw new DomainException("customer.name", "Full name must be at least 3 characters.");
        if (!MailAddress.TryCreate(email, out var mail) || mail.Address != email.Trim())
            throw new DomainException("customer.email", "Email is not valid.");

        var customer = new Customer
        {
            Id = CustomerId.New(),
            FullName = fullName.Trim(),
            NationalId = nationalId,
            Phone = phone,
            Email = mail.Address.ToLowerInvariant(),
            RegisteredAtUtc = nowUtc,
        };
        customer.Raise(new CustomerRegistered(customer.Id, customer.Email, nowUtc));
        return customer;
    }
}

public sealed record CustomerRegistered(CustomerId CustomerId, string Email, DateTime OccurredAtUtc) : IDomainEvent;
