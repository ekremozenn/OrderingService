using Microsoft.EntityFrameworkCore;
using Ordering.Application.Abstractions.Data;
using Ordering.Application.Abstractions.Messaging;
using Ordering.Domain.Customers;
using Ordering.Domain.Orders;
using Ordering.Domain.SharedKernel;

namespace Ordering.Infrastructure.Persistence;

public sealed class OrderingDbContext(DbContextOptions<OrderingDbContext> options, IDomainEventPublisher publisher)
    : DbContext(options), IUnitOfWork, IReadDbContext
{
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Order> Orders => Set<Order>();

    IQueryable<Customer> IReadDbContext.Customers => Customers.AsNoTracking();
    IQueryable<Order> IReadDbContext.Orders => Orders.AsNoTracking();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.ApplyConfigurationsFromAssembly(typeof(OrderingDbContext).Assembly);

    /// <summary>
    /// Saves all changes in one transaction, then publishes the domain events raised by the aggregates.
    /// Events are published after the commit, so handlers never see uncommitted data.
    /// (For guaranteed delivery to other services, the next step is a transactional outbox.)
    /// </summary>
    async Task IUnitOfWork.SaveChangesAsync(CancellationToken ct)
    {
        var aggregates = ChangeTracker.Entries<IHasDomainEvents>().Select(e => e.Entity).ToList();
        var events = aggregates.SelectMany(a => a.DomainEvents).ToList();
        aggregates.ForEach(a => a.ClearDomainEvents());

        await SaveChangesAsync(ct);

        foreach (var domainEvent in events)
            await publisher.PublishAsync(domainEvent, ct);
    }
}
