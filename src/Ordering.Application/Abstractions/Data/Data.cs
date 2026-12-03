using Ordering.Domain.Customers;
using Ordering.Domain.Orders;

namespace Ordering.Application.Abstractions.Data;

/// <summary>Commits the changes of one use case atomically and then publishes domain events.</summary>
public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken ct);
}

/// <summary>
/// Read side of CQRS: queries read directly with no-tracking projections into DTOs,
/// bypassing repositories and aggregates (which exist to protect writes).
/// </summary>
public interface IReadDbContext
{
    IQueryable<Order> Orders { get; }
    IQueryable<Customer> Customers { get; }
}

public interface IClock
{
    DateTime UtcNow { get; }
}

/// <summary>Port for sending notifications (e-mail/SMS). The infrastructure decides how.</summary>
public interface INotificationSender
{
    Task SendAsync(string recipient, string message, CancellationToken ct);
}
