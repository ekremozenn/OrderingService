namespace Ordering.Domain.Customers;

public interface ICustomerRepository
{
    Task<Customer?> GetByIdAsync(CustomerId id, CancellationToken ct);
    Task<bool> ExistsWithNationalIdAsync(NationalId nationalId, CancellationToken ct);
    void Add(Customer customer);
}
