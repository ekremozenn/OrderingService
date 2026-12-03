using Microsoft.EntityFrameworkCore;
using Ordering.Domain.Customers;
using Ordering.Domain.Orders;

namespace Ordering.Infrastructure.Persistence;

internal sealed class CustomerRepository(OrderingDbContext db) : ICustomerRepository
{
    public Task<Customer?> GetByIdAsync(CustomerId id, CancellationToken ct) => db.Customers.SingleOrDefaultAsync(c => c.Id == id, ct);
    public Task<bool> ExistsWithNationalIdAsync(NationalId nationalId, CancellationToken ct) => db.Customers.AnyAsync(c => c.NationalId == nationalId, ct);
    public void Add(Customer customer) => db.Customers.Add(customer);
}

internal sealed class OrderRepository(OrderingDbContext db) : IOrderRepository
{
    public Task<Order?> GetByIdAsync(OrderId id, CancellationToken ct) => db.Orders.SingleOrDefaultAsync(o => o.Id == id, ct);
    public void Add(Order order) => db.Orders.Add(order);
}
