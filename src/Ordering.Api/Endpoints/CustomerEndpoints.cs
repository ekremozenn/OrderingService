using Ordering.Api.Infrastructure;
using Ordering.Application.Abstractions.Messaging;
using Ordering.Application.Customers;
using Ordering.Application.Orders;

namespace Ordering.Api.Endpoints;

internal static class CustomerEndpoints
{
    public static void MapCustomerEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/customers").WithTags("Customers");

        group.MapPost("/", async (RegisterCustomerCommand command, ISender sender, CancellationToken ct) =>
                (await sender.Send(command, ct)).ToHttp(id => Results.Created($"/api/customers/{id}", new { id })))
            .WithIdempotency()
            .WithSummary("Register a customer (T.C. Kimlik No and phone are validated)");

        group.MapGet("/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
                (await sender.Send(new GetCustomerQuery(id), ct)).ToHttp(Results.Ok))
            .WithSummary("Get a customer");

        group.MapGet("/{id:guid}/orders", async (Guid id, int? page, int? pageSize, ISender sender, CancellationToken ct) =>
                (await sender.Send(new GetCustomerOrdersQuery(id, page ?? 1, pageSize ?? 20), ct)).ToHttp(Results.Ok))
            .WithSummary("List a customer's orders (paged)");
    }
}
