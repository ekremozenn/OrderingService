using Microsoft.EntityFrameworkCore;
using Ordering.Application.Abstractions.Data;
using Ordering.Application.Abstractions.Messaging;
using Ordering.Application.Common;
using Ordering.Domain.Customers;
using Ordering.Domain.Orders;

namespace Ordering.Application.Orders;

public sealed record OrderLineDto(string ProductCode, string ProductName, decimal UnitPrice, int Quantity, decimal LineTotal);

public sealed record OrderDetailsDto(
    Guid Id,
    Guid CustomerId,
    string Status,
    decimal Total,
    string Currency,
    string ShippingAddress,
    DateTime PlacedAtUtc,
    DateTime? PaidAtUtc,
    DateTime? ShippedAtUtc,
    string? TrackingNumber,
    string? CancellationReason,
    IReadOnlyList<OrderLineDto> Lines);

public sealed record OrderSummaryDto(Guid Id, string Status, decimal Total, string Currency, int ItemCount, DateTime PlacedAtUtc);

// ---------- Get order ----------

public sealed record GetOrderQuery(Guid OrderId) : IQuery<Result<OrderDetailsDto>>;

public sealed class GetOrderHandler(IReadDbContext db) : IQueryHandler<GetOrderQuery, Result<OrderDetailsDto>>
{
    public async Task<Result<OrderDetailsDto>> Handle(GetOrderQuery query, CancellationToken ct)
    {
        var id = new OrderId(query.OrderId);
        var order = await db.Orders.Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == id, ct);
        if (order is null)
            return Error.NotFound("order.not_found", $"Order {query.OrderId} was not found.");

        var a = order.ShippingAddress;
        return new OrderDetailsDto(
            order.Id.Value,
            order.CustomerId.Value,
            order.Status.ToString(),
            order.Total.Amount,
            order.Total.Currency,
            $"{a.Street}, {a.District}/{a.City} {a.PostalCode}",
            order.PlacedAtUtc,
            order.PaidAtUtc,
            order.ShippedAtUtc,
            order.TrackingNumber,
            order.CancellationReason,
            order.Lines.Select(l => new OrderLineDto(l.ProductCode, l.ProductName, l.UnitPrice.Amount, l.Quantity, l.LineTotal.Amount)).ToList());
    }
}

// ---------- Customer's orders (paged) ----------

public sealed record GetCustomerOrdersQuery(Guid CustomerId, int Page = 1, int PageSize = 20)
    : IQuery<Result<PagedResult<OrderSummaryDto>>>;

public sealed class GetCustomerOrdersHandler(IReadDbContext db)
    : IQueryHandler<GetCustomerOrdersQuery, Result<PagedResult<OrderSummaryDto>>>
{
    public async Task<Result<PagedResult<OrderSummaryDto>>> Handle(GetCustomerOrdersQuery query, CancellationToken ct)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);
        var customerId = new CustomerId(query.CustomerId);

        if (!await db.Customers.AnyAsync(c => c.Id == customerId, ct))
            return Error.NotFound("customer.not_found", $"Customer {query.CustomerId} was not found.");

        var orders = db.Orders.Where(o => o.CustomerId == customerId);
        var total = await orders.CountAsync(ct);

        // Projection: only the columns the screen needs, no change tracking.
        var items = await orders
            .OrderByDescending(o => o.PlacedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(o => new OrderSummaryDto(
                o.Id.Value, o.Status.ToString(), o.Total.Amount, o.Total.Currency, o.Lines.Sum(l => l.Quantity), o.PlacedAtUtc))
            .ToListAsync(ct);

        return new PagedResult<OrderSummaryDto>(items, page, pageSize, total);
    }
}
