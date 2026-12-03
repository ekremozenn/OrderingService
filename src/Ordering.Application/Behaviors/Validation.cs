using Ordering.Application.Abstractions.Messaging;

namespace Ordering.Application.Behaviors;

public sealed record ValidationFailure(string Property, string Message);

/// <summary>Validates a request before its handler runs.</summary>
public interface IValidator<in T>
{
    IEnumerable<ValidationFailure> Validate(T instance);
}

public sealed class ValidationException(IReadOnlyList<ValidationFailure> failures)
    : Exception("One or more validation errors occurred.")
{
    public IReadOnlyList<ValidationFailure> Failures { get; } = failures;
}

/// <summary>Runs every validator registered for the request; stops the pipeline on failure.</summary>
public sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : IRequest<TResponse>
{
    public Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        var failures = validators.SelectMany(v => v.Validate(request)).ToList();
        return failures.Count > 0 ? throw new ValidationException(failures) : next();
    }
}
