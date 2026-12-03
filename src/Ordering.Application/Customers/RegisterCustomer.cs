using System.Net.Mail;
using Ordering.Application.Abstractions.Data;
using Ordering.Application.Abstractions.Messaging;
using Ordering.Application.Behaviors;
using Ordering.Application.Common;
using Ordering.Domain.Customers;
using TurkishValidators;

namespace Ordering.Application.Customers;

public sealed record RegisterCustomerCommand(string FullName, string NationalId, string Phone, string Email)
    : ICommand<Result<Guid>>;

public sealed class RegisterCustomerValidator : IValidator<RegisterCustomerCommand>
{
    public IEnumerable<ValidationFailure> Validate(RegisterCustomerCommand c)
    {
        if (string.IsNullOrWhiteSpace(c.FullName) || c.FullName.Trim().Length is < 3 or > 100)
            yield return new(nameof(c.FullName), "Full name must be 3-100 characters.");
        if (!TcKimlikNo.IsValid(c.NationalId))
            yield return new(nameof(c.NationalId), "T.C. Kimlik No is not valid.");
        if (!TurkishPhoneNumber.IsValidMobile(c.Phone))
            yield return new(nameof(c.Phone), "Phone must be a Turkish mobile number.");
        if (string.IsNullOrWhiteSpace(c.Email) || !MailAddress.TryCreate(c.Email, out var mail) || mail.Address != c.Email.Trim())
            yield return new(nameof(c.Email), "Email is not valid.");
    }
}

public sealed class RegisterCustomerHandler(ICustomerRepository customers, IUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<RegisterCustomerCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(RegisterCustomerCommand command, CancellationToken ct)
    {
        var nationalId = NationalId.Create(command.NationalId);
        if (await customers.ExistsWithNationalIdAsync(nationalId, ct))
            return Error.Conflict("customer.duplicate", "A customer with this T.C. Kimlik No already exists.");

        var customer = Customer.Register(command.FullName, nationalId, PhoneNumber.Create(command.Phone), command.Email, clock.UtcNow);
        customers.Add(customer);
        await unitOfWork.SaveChangesAsync(ct);
        return customer.Id.Value;
    }
}
