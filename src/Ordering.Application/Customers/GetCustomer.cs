using Microsoft.EntityFrameworkCore;
using Ordering.Application.Abstractions.Data;
using Ordering.Application.Abstractions.Messaging;
using Ordering.Application.Common;
using Ordering.Domain.Customers;

namespace Ordering.Application.Customers;

public sealed record CustomerDto(Guid Id, string FullName, string NationalIdMasked, string Phone, string Email, DateTime RegisteredAtUtc);

public sealed record GetCustomerQuery(Guid CustomerId) : IQuery<Result<CustomerDto>>;

public sealed class GetCustomerHandler(IReadDbContext db) : IQueryHandler<GetCustomerQuery, Result<CustomerDto>>
{
    public async Task<Result<CustomerDto>> Handle(GetCustomerQuery query, CancellationToken ct)
    {
        var id = new CustomerId(query.CustomerId);
        var customer = await db.Customers.Where(c => c.Id == id).SingleOrDefaultAsync(ct);

        return customer is null
            ? Error.NotFound("customer.not_found", $"Customer {query.CustomerId} was not found.")
            : new CustomerDto(customer.Id.Value, customer.FullName, customer.NationalId.Masked,
                customer.Phone.Value, customer.Email, customer.RegisteredAtUtc);
    }
}
