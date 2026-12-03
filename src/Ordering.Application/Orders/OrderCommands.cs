using Ordering.Application.Abstractions.Data;
using Ordering.Application.Abstractions.Messaging;
using Ordering.Application.Behaviors;
using Ordering.Application.Common;
using Ordering.Domain.Customers;
using Ordering.Domain.Orders;
using Ordering.Domain.SharedKernel;

namespace Ordering.Application.Orders;

public sealed record AddressInput(string City, string District, string Street, string PostalCode);
public sealed record OrderLineInput(string ProductCode, string ProductName, decimal UnitPrice, int Quantity);

// ---------- Place order ----------

public sealed record PlaceOrderCommand(Guid CustomerId, AddressInput ShippingAddress, IReadOnlyList<OrderLineInput> Lines, string Currency = "TRY")
    : ICommand<Result<Guid>>;

public sealed class PlaceOrderValidator : IValidator<PlaceOrderCommand>
{
    public IEnumerable<ValidationFailure> Validate(PlaceOrderCommand c)
    {
        if (c.CustomerId == Guid.Empty)
            yield return new(nameof(c.CustomerId), "Customer is required.");
        if (c.ShippingAddress is null)
            yield return new(nameof(c.ShippingAddress), "Shipping address is required.");
        if (c.Lines is null || c.Lines.Count == 0)
        {
            yield return new(nameof(c.Lines), "At least one product is required.");
            yield break;
        }

        for (var i = 0; i < c.Lines.Count; i++)
        {
            var line = c.Lines[i];
            if (string.IsNullOrWhiteSpace(line.ProductCode))
                yield return new($"Lines[{i}].ProductCode", "Product code is required.");
            if (line.UnitPrice <= 0)
                yield return new($"Lines[{i}].UnitPrice", "Unit price must be greater than zero.");
            if (line.Quantity is < 1 or > Order.MaxQuantityPerProduct)
                yield return new($"Lines[{i}].Quantity", $"Quantity must be between 1 and {Order.MaxQuantityPerProduct}.");
        }
    }
}

public sealed class PlaceOrderHandler(ICustomerRepository customers, IOrderRepository orders, IUnitOfWork unitOfWork, IClock clock)
    : ICommandHandler<PlaceOrderCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(PlaceOrderCommand command, CancellationToken ct)
    {
        var customerId = new CustomerId(command.CustomerId);
        if (await customers.GetByIdAsync(customerId, ct) is null)
            return Error.NotFound("customer.not_found", $"Customer {command.CustomerId} was not found.");

        var a = command.ShippingAddress;
        var order = Order.Place(
            customerId,
            Address.Create(a.City, a.District, a.Street, a.PostalCode),
            command.Lines.Select(l => (l.ProductCode, l.ProductName, Money.Of(l.UnitPrice, command.Currency), l.Quantity)),
            clock.UtcNow);

        orders.Add(order);
        await unitOfWork.SaveChangesAsync(ct);
        return order.Id.Value;
    }
}

// ---------- Status changes ----------

public sealed record PayOrderCommand(Guid OrderId) : ICommand<Result<Unit>>;
public sealed record ShipOrderCommand(Guid OrderId, string TrackingNumber) : ICommand<Result<Unit>>;
public sealed record CancelOrderCommand(Guid OrderId, string Reason) : ICommand<Result<Unit>>;

public sealed class ShipOrderValidator : IValidator<ShipOrderCommand>
{
    public IEnumerable<ValidationFailure> Validate(ShipOrderCommand c)
    {
        if (string.IsNullOrWhiteSpace(c.TrackingNumber))
            yield return new(nameof(c.TrackingNumber), "Tracking number is required.");
    }
}

public sealed class CancelOrderValidator : IValidator<CancelOrderCommand>
{
    public IEnumerable<ValidationFailure> Validate(CancelOrderCommand c)
    {
        if (string.IsNullOrWhiteSpace(c.Reason) || c.Reason.Length > 500)
            yield return new(nameof(c.Reason), "Reason is required (max 500 characters).");
    }
}

/// <summary>Shared shape of "load aggregate → call one domain method → save".</summary>
public abstract class OrderCommandHandler<TCommand>(IOrderRepository orders, IUnitOfWork unitOfWork)
    : ICommandHandler<TCommand, Result<Unit>> where TCommand : ICommand<Result<Unit>>
{
    protected abstract Guid OrderIdOf(TCommand command);
    protected abstract void Apply(Order order, TCommand command);

    public async Task<Result<Unit>> Handle(TCommand command, CancellationToken ct)
    {
        var order = await orders.GetByIdAsync(new OrderId(OrderIdOf(command)), ct);
        if (order is null)
            return Error.NotFound("order.not_found", $"Order {OrderIdOf(command)} was not found.");

        Apply(order, command);
        await unitOfWork.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public sealed class PayOrderHandler(IOrderRepository orders, IUnitOfWork uow, IClock clock) : OrderCommandHandler<PayOrderCommand>(orders, uow)
{
    protected override Guid OrderIdOf(PayOrderCommand c) => c.OrderId;
    protected override void Apply(Order order, PayOrderCommand c) => order.MarkAsPaid(clock.UtcNow);
}

public sealed class ShipOrderHandler(IOrderRepository orders, IUnitOfWork uow, IClock clock) : OrderCommandHandler<ShipOrderCommand>(orders, uow)
{
    protected override Guid OrderIdOf(ShipOrderCommand c) => c.OrderId;
    protected override void Apply(Order order, ShipOrderCommand c) => order.Ship(c.TrackingNumber, clock.UtcNow);
}

public sealed class CancelOrderHandler(IOrderRepository orders, IUnitOfWork uow, IClock clock) : OrderCommandHandler<CancelOrderCommand>(orders, uow)
{
    protected override Guid OrderIdOf(CancelOrderCommand c) => c.OrderId;
    protected override void Apply(Order order, CancelOrderCommand c) => order.Cancel(c.Reason, clock.UtcNow);
}
