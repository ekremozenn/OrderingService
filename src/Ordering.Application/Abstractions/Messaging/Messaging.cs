namespace Ordering.Application.Abstractions.Messaging;

/// <summary>A request handled by exactly one handler.</summary>
public interface IRequest<TResponse>;

/// <summary>Write side: changes state.</summary>
public interface ICommand<TResponse> : IRequest<TResponse>;

/// <summary>Read side: never changes state.</summary>
public interface IQuery<TResponse> : IRequest<TResponse>;

public interface IRequestHandler<in TRequest, TResponse> where TRequest : IRequest<TResponse>
{
    Task<TResponse> Handle(TRequest request, CancellationToken ct);
}

public interface ICommandHandler<in TCommand, TResponse> : IRequestHandler<TCommand, TResponse>
    where TCommand : ICommand<TResponse>;

public interface IQueryHandler<in TQuery, TResponse> : IRequestHandler<TQuery, TResponse>
    where TQuery : IQuery<TResponse>;

public delegate Task<TResponse> RequestHandlerDelegate<TResponse>();

/// <summary>Cross-cutting step that wraps every handler (decorator / chain of responsibility).</summary>
public interface IPipelineBehavior<in TRequest, TResponse> where TRequest : IRequest<TResponse>
{
    Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct);
}

/// <summary>Sends a command or query to its handler through the pipeline behaviors.</summary>
public interface ISender
{
    Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken ct = default);
}

public interface IDomainEventHandler<in TEvent> where TEvent : Ordering.Domain.SharedKernel.IDomainEvent
{
    Task Handle(TEvent domainEvent, CancellationToken ct);
}
