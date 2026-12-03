using Ordering.Api.Infrastructure;
using Ordering.Application.Abstractions.Messaging;
using Ordering.Application.Orders;

namespace Ordering.Api.Endpoints;

internal sealed record ShipOrderRequest(string TrackingNumber);
internal sealed record CancelOrderRequest(string Reason);

internal static class OrderEndpoints
{
    public static void MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/orders").WithTags("Orders");

        // Placing an order must never happen twice: an Idempotency-Key is required.
        group.MapPost("/", async (PlaceOrderCommand command, ISender sender, CancellationToken ct) =>
                (await sender.Send(command, ct)).ToHttp(id => Results.Created($"/api/orders/{id}", new { id })))
            .WithIdempotency(requireKey: true)
            .WithSummary("Place an order (requires Idempotency-Key header)");

        group.MapGet("/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
                (await sender.Send(new GetOrderQuery(id), ct)).ToHttp(Results.Ok))
            .WithSummary("Get an order with its lines");

        group.MapPost("/{id:guid}/pay", async (Guid id, ISender sender, CancellationToken ct) =>
                (await sender.Send(new PayOrderCommand(id), ct)).ToHttp(_ => Results.NoContent()))
            .WithIdempotency()
            .WithSummary("Mark an order as paid");

        group.MapPost("/{id:guid}/ship", async (Guid id, ShipOrderRequest body, ISender sender, CancellationToken ct) =>
                (await sender.Send(new ShipOrderCommand(id, body.TrackingNumber), ct)).ToHttp(_ => Results.NoContent()))
            .WithIdempotency()
            .WithSummary("Ship a paid order");

        group.MapPost("/{id:guid}/cancel", async (Guid id, CancelOrderRequest body, ISender sender, CancellationToken ct) =>
                (await sender.Send(new CancelOrderCommand(id, body.Reason), ct)).ToHttp(_ => Results.NoContent()))
            .WithIdempotency()
            .WithSummary("Cancel an order that has not shipped");
    }
}
