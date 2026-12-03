namespace Ordering.Domain.SharedKernel;

/// <summary>An object with an identity that stays the same while its attributes change.</summary>
public abstract class Entity<TId> where TId : notnull
{
    public TId Id { get; protected init; } = default!;
}

/// <summary>Marker for events that describe something that happened in the domain.</summary>
public interface IDomainEvent
{
    DateTime OccurredAtUtc { get; }
}

/// <summary>
/// Consistency boundary. All changes to the aggregate go through its root, which enforces the
/// invariants and records domain events that are published after the transaction commits.
/// </summary>
public abstract class AggregateRoot<TId> : Entity<TId>, IHasDomainEvents where TId : notnull
{
    private readonly List<IDomainEvent> _domainEvents = [];

    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents;

    protected void Raise(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);

    public void ClearDomainEvents() => _domainEvents.Clear();
}

public interface IHasDomainEvents
{
    IReadOnlyCollection<IDomainEvent> DomainEvents { get; }
    void ClearDomainEvents();
}

/// <summary>Thrown when a business rule would be broken.</summary>
public sealed class DomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
