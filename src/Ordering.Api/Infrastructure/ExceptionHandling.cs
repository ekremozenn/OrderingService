using Microsoft.AspNetCore.Diagnostics;
using Ordering.Application.Behaviors;
using Ordering.Application.Common;
using Ordering.Domain.SharedKernel;

namespace Ordering.Api.Infrastructure;

/// <summary>Turns validation and business-rule exceptions into RFC 7807 problem responses.</summary>
internal sealed class ExceptionToProblemHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        IResult? result = exception switch
        {
            ValidationException v => Results.ValidationProblem(
                v.Failures.GroupBy(f => f.Property).ToDictionary(g => g.Key, g => g.Select(f => f.Message).ToArray())),
            DomainException d => Results.Problem(
                title: "Business rule violated", detail: d.Message, statusCode: StatusCodes.Status422UnprocessableEntity,
                extensions: new Dictionary<string, object?> { ["code"] = d.Code }),
            _ => null,
        };

        if (result is null)
            return false; // let the default handler return a 500

        await result.ExecuteAsync(http);
        return true;
    }
}

internal static class ResultExtensions
{
    /// <summary>Maps an application <see cref="Result{T}"/> to an HTTP response.</summary>
    public static IResult ToHttp<T>(this Result<T> result, Func<T, IResult> onSuccess)
        => result.Match(onSuccess, error => Results.Problem(
            title: error.Type switch
            {
                ErrorType.NotFound => "Not found",
                ErrorType.Conflict => "Conflict",
                _ => "Invalid request",
            },
            detail: error.Message,
            statusCode: error.Type switch
            {
                ErrorType.NotFound => StatusCodes.Status404NotFound,
                ErrorType.Conflict => StatusCodes.Status409Conflict,
                _ => StatusCodes.Status400BadRequest,
            },
            extensions: new Dictionary<string, object?> { ["code"] = error.Code }));
}
