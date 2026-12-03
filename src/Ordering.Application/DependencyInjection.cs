using Microsoft.Extensions.DependencyInjection;
using Ordering.Application.Abstractions.Messaging;
using Ordering.Application.Behaviors;

namespace Ordering.Application;

public static class DependencyInjection
{
    /// <summary>Registers the sender, pipeline behaviors and every handler/validator in this assembly.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<ISender, Sender>();
        services.AddScoped<IDomainEventPublisher, DomainEventPublisher>();

        // Order matters: logging wraps validation, which wraps the handler.
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(LoggingBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));

        var openInterfaces = new[] { typeof(IRequestHandler<,>), typeof(IValidator<>), typeof(IDomainEventHandler<>) };
        var types = typeof(DependencyInjection).Assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false });

        foreach (var type in types)
        {
            foreach (var @interface in type.GetInterfaces().Where(i => i.IsGenericType && openInterfaces.Contains(i.GetGenericTypeDefinition())))
                services.AddScoped(@interface, type);
        }

        return services;
    }
}
