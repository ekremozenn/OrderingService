using Ordering.Domain.Customers;
using Ordering.Domain.SharedKernel;

namespace Ordering.Domain.Orders;

public readonly record struct OrderId(Guid Value)
{
    public static OrderId New() => new(Guid.CreateVersion7());
}

public enum OrderStatus
{
    Placed = 1,
    Paid = 2,
    Shipped = 3,
    Cancelled = 4,
}

/// <summary>Entity inside the Order aggregate: only reachable through <see cref="Order"/>.</summary>
public sealed class OrderLine : Entity<int>
{
    private OrderLine() { } // EF Core

    internal OrderLine(string productCode, string productName, Money unitPrice, int quantity)
    {
        ProductCode = productCode;
        ProductName = productName;
        UnitPrice = unitPrice;
        Quantity = quantity;
    }

    public string ProductCode { get; private set; } = null!;
    public string ProductName { get; private set; } = null!;
    public Money UnitPrice { get; private set; } = null!;
    public int Quantity { get; private set; }

    public Money LineTotal => UnitPrice.Multiply(Quantity);

    internal void Increase(int quantity) => Quantity += quantity;
}

/// <summary>
/// Aggregate root. Invariants enforced here:
/// an order has 1-20 distinct products, quantities are 1-100, all prices share one currency,
/// and status changes follow Placed → Paid → Shipped (cancel only before shipping).
/// </summary>
public sealed class Order : AggregateRoot<OrderId>
{
    public const int MaxDistinctProducts = 20;
    public const int MaxQuantityPerProduct = 100;

    private readonly List<OrderLine> _lines = [];

    private Order() { } // EF Core

    public CustomerId CustomerId { get; private set; }
    public Address ShippingAddress { get; private set; } = null!;
    public OrderStatus Status { get; private set; }
    public Money Total { get; private set; } = null!;
    public DateTime PlacedAtUtc { get; private set; }
    public DateTime? PaidAtUtc { get; private set; }
    public DateTime? ShippedAtUtc { get; private set; }
    public string? TrackingNumber { get; private set; }
    public string? CancellationReason { get; private set; }
    public IReadOnlyList<OrderLine> Lines => _lines;

    public static Order Place(
        CustomerId customerId,
        Address shippingAddress,
        IEnumerable<(string ProductCode, string ProductName, Money UnitPrice, int Quantity)> items,
        DateTime nowUtc)
    {
        var order = new Order
        {
            Id = OrderId.New(),
            CustomerId = customerId,
            ShippingAddress = shippingAddress,
            Status = OrderStatus.Placed,
            PlacedAtUtc = nowUtc,
        };

        foreach (var item in items)
            order.AddLine(item.ProductCode, item.ProductName, item.UnitPrice, item.Quantity);

        if (order._lines.Count == 0)
            throw new DomainException("order.empty", "An order must contain at least one product.");

        order.Total = order._lines.Select(l => l.LineTotal).Aggregate((a, b) => a.Add(b));
        order.Raise(new OrderPlaced(order.Id, customerId, order.Total, nowUtc));
        return order;
    }

    private void AddLine(string productCode, string productName, Money unitPrice, int quantity)
    {
        if (string.IsNullOrWhiteSpace(productCode))
            throw new DomainException("order.product_code", "Product code is required.");
        if (quantity is < 1 or > MaxQuantityPerProduct)
            throw new DomainException("order.quantity", $"Quantity must be between 1 and {MaxQuantityPerProduct}.");
        if (_lines.Count > 0 && _lines[0].UnitPrice.Currency != unitPrice.Currency)
            throw new DomainException("order.currency", "All products in an order must use the same currency.");

        // Same product twice → one line with the combined quantity.
        var existing = _lines.FirstOrDefault(l => l.ProductCode == productCode);
        if (existing is not null)
        {
            if (existing.UnitPrice != unitPrice)
                throw new DomainException("order.price_mismatch", $"Product {productCode} appears with two different prices.");
            if (existing.Quantity + quantity > MaxQuantityPerProduct)
                throw new DomainException("order.quantity", $"Quantity must be between 1 and {MaxQuantityPerProduct}.");
            existing.Increase(quantity);
            return;
        }

        if (_lines.Count == MaxDistinctProducts)
            throw new DomainException("order.too_many_lines", $"An order can contain at most {MaxDistinctProducts} products.");

        _lines.Add(new OrderLine(productCode, productName, unitPrice, quantity));
    }

    public void MarkAsPaid(DateTime nowUtc)
    {
        EnsureStatus(OrderStatus.Placed, "pay");
        Status = OrderStatus.Paid;
        PaidAtUtc = nowUtc;
        Raise(new OrderPaid(Id, Total, nowUtc));
    }

    public void Ship(string trackingNumber, DateTime nowUtc)
    {
        EnsureStatus(OrderStatus.Paid, "ship");
        if (string.IsNullOrWhiteSpace(trackingNumber))
            throw new DomainException("order.tracking", "Tracking number is required.");

        Status = OrderStatus.Shipped;
        ShippedAtUtc = nowUtc;
        TrackingNumber = trackingNumber.Trim();
        Raise(new OrderShipped(Id, TrackingNumber, nowUtc));
    }

    public void Cancel(string reason, DateTime nowUtc)
    {
        if (Status is OrderStatus.Shipped or OrderStatus.Cancelled)
            throw new DomainException("order.cannot_cancel", $"A {Status.ToString().ToLowerInvariant()} order cannot be cancelled.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainException("order.cancel_reason", "Cancellation reason is required.");

        var wasPaid = Status == OrderStatus.Paid;
        Status = OrderStatus.Cancelled;
        CancellationReason = reason.Trim();
        Raise(new OrderCancelled(Id, CancellationReason, RefundRequired: wasPaid, nowUtc));
    }

    private void EnsureStatus(OrderStatus expected, string action)
    {
        if (Status != expected)
            throw new DomainException("order.invalid_status", $"Cannot {action} an order that is {Status.ToString().ToLowerInvariant()}.");
    }
}

public sealed record OrderPlaced(OrderId OrderId, CustomerId CustomerId, Money Total, DateTime OccurredAtUtc) : IDomainEvent;
public sealed record OrderPaid(OrderId OrderId, Money Amount, DateTime OccurredAtUtc) : IDomainEvent;
public sealed record OrderShipped(OrderId OrderId, string TrackingNumber, DateTime OccurredAtUtc) : IDomainEvent;
public sealed record OrderCancelled(OrderId OrderId, string Reason, bool RefundRequired, DateTime OccurredAtUtc) : IDomainEvent;
