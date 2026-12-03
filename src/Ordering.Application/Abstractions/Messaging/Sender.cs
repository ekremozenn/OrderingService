using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Ordering.Domain.SharedKernel;

namespace Ordering.Application.Abstractions.Messaging;

/// <summary>
/// A small mediator (~60 lines) instead of a third-party library.
/// Resolves the handler for the request's runtime type and runs it inside the registered behaviors.
/// </summary>
public sealed class Sender(IServiceProvider services) : ISender
{
    private static readonly ConcurrentDictionary<(Type, Type), object> Wrappers = new();

    public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var wrapper = (RequestWrapper<TResponse>)Wrappers.GetOrAdd(
            (request.GetType(), typeof(TResponse)),
            key => Activator.CreateInstance(typeof(RequestWrapper<,>).MakeGenericType(key.Item1, key.Item2))!);

        return wrapper.Handle(request, services, ct);
    }
}

internal abstract class RequestWrapper<TResponse>
{
    public abstract Task<TResponse> Handle(object request, IServiceProvider services, CancellationToken ct);
}

internal sealed class RequestWrapper<TRequest, TResponse> : RequestWrapper<TResponse>
    where TRequest : IRequest<TResponse>
{
    public override Task<TResponse> Handle(object request, IServiceProvider services, CancellationToken ct)
    {
        var typed = (TRequest)request;
        var handler = services.GetRequiredService<IRequestHandler<TRequest, TResponse>>();

        RequestHandlerDelegate<TResponse> pipeline = () => handler.Handle(typed, ct);

        // Registration order = execution order (first registered is outermost).
        foreach (var behavior in services.GetServices<IPipelineBehavior<TRequest, TResponse>>().Reverse())
        {
            var next = pipeline;
            pipeline = () => behavior.Handle(typed, next, ct);
        }

        return pipeline();
    }
}

/// <summary>Publishes domain events to every registered <see cref="IDomainEventHandler{TEvent}"/>.</summary>
public interface IDomainEventPublisher
{
    Task PublishAsync(IDomainEvent domainEvent, CancellationToken ct);
}

public sealed class DomainEventPublisher(IServiceProvider services) : IDomainEventPublisher
{
    public async Task PublishAsync(IDomainEvent domainEvent, CancellationToken ct)
    {
        var handlerType = typeof(IDomainEventHandler<>).MakeGenericType(domainEvent.GetType());
        foreach (var handler in services.GetServices(handlerType))
            await (Task)handlerType.GetMethod("Handle")!.Invoke(handler, [domainEvent, ct])!;
    }
}
