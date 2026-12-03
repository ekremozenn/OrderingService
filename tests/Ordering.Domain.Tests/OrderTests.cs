using Ordering.Domain.Customers;
using Ordering.Domain.Orders;
using Ordering.Domain.SharedKernel;

namespace Ordering.Domain.Tests;

public class OrderTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Address Home = Address.Create("İstanbul", "Kadıköy", "Moda Cad. 1", "34710");

    private static Order PlaceOrder(params (string Code, decimal Price, int Qty)[] lines)
        => Order.Place(CustomerId.New(), Home,
            lines.Select(l => (l.Code, $"Product {l.Code}", Money.Of(l.Price), l.Qty)), Now);

    [Fact]
    public void Placing_an_order_calculates_the_total_and_raises_OrderPlaced()
    {
        var order = PlaceOrder(("KB", 2499.90m, 1), ("MS", 799.50m, 2));

        Assert.Equal(OrderStatus.Placed, order.Status);
        Assert.Equal(Money.Of(4098.90m), order.Total);
        var placed = Assert.IsType<OrderPlaced>(Assert.Single(order.DomainEvents));
        Assert.Equal(order.Total, placed.Total);
    }

    [Fact]
    public void Same_product_twice_is_merged_into_one_line()
    {
        var order = PlaceOrder(("KB", 100m, 1), ("KB", 100m, 2));

        var line = Assert.Single(order.Lines);
        Assert.Equal(3, line.Quantity);
        Assert.Equal(300m, order.Total.Amount);
    }

    [Fact]
    public void Same_product_with_two_prices_is_rejected()
        => AssertRule("order.price_mismatch", () => PlaceOrder(("KB", 100m, 1), ("KB", 90m, 1)));

    [Fact]
    public void Empty_orders_are_rejected() => AssertRule("order.empty", () => PlaceOrder());

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void Quantity_must_be_in_range(int quantity) => AssertRule("order.quantity", () => PlaceOrder(("KB", 1m, quantity)));

    [Fact]
    public void At_most_20_distinct_products()
        => AssertRule("order.too_many_lines", () => PlaceOrder(Enumerable.Range(1, 21).Select(i => ($"P{i}", 1m, 1)).ToArray()));

    [Fact]
    public void Mixed_currencies_are_rejected()
        => AssertRule("order.currency", () => Order.Place(CustomerId.New(), Home,
            [("A", "A", Money.Of(1, "TRY"), 1), ("B", "B", Money.Of(1, "EUR"), 1)], Now));

    [Fact]
    public void Follows_the_lifecycle_placed_paid_shipped()
    {
        var order = PlaceOrder(("KB", 100m, 1));
        order.MarkAsPaid(Now);
        order.Ship("YK123", Now);

        Assert.Equal(OrderStatus.Shipped, order.Status);
        Assert.Equal("YK123", order.TrackingNumber);
        Assert.Collection(order.DomainEvents,
            e => Assert.IsType<OrderPlaced>(e),
            e => Assert.IsType<OrderPaid>(e),
            e => Assert.IsType<OrderShipped>(e));
    }

    [Fact]
    public void Cannot_ship_an_unpaid_order()
        => AssertRule("order.invalid_status", () => PlaceOrder(("KB", 100m, 1)).Ship("YK1", Now));

    [Fact]
    public void Cancelling_a_paid_order_requires_a_refund()
    {
        var order = PlaceOrder(("KB", 100m, 1));
        order.MarkAsPaid(Now);
        order.Cancel("Müşteri vazgeçti", Now);

        var cancelled = Assert.IsType<OrderCancelled>(order.DomainEvents.Last());
        Assert.True(cancelled.RefundRequired);
    }

    [Fact]
    public void Shipped_orders_cannot_be_cancelled()
    {
        var order = PlaceOrder(("KB", 100m, 1));
        order.MarkAsPaid(Now);
        order.Ship("YK1", Now);
        AssertRule("order.cannot_cancel", () => order.Cancel("late", Now));
    }

    private static void AssertRule(string code, Action act)
        => Assert.Equal(code, Assert.Throws<DomainException>(act).Code);
}

public class ValueObjectTests
{
    [Fact]
    public void Money_is_compared_by_value_and_rounded()
    {
        Assert.Equal(Money.Of(10.005m), Money.Of(10.01m));
        Assert.NotEqual(Money.Of(10m, "TRY"), Money.Of(10m, "EUR"));
    }

    [Fact]
    public void Money_rejects_mixing_currencies()
        => Assert.Throws<DomainException>(() => Money.Of(1, "TRY").Add(Money.Of(1, "USD")));

    [Theory]
    [InlineData(-1, "TRY")]
    [InlineData(1, "tl")]
    public void Money_rejects_invalid_values(decimal amount, string currency)
        => Assert.Throws<DomainException>(() => Money.Of(amount, currency));

    [Fact]
    public void NationalId_uses_TurkishValidators_and_masks_the_value()
    {
        Assert.Equal("100******46", NationalId.Create("10000000146").Masked);
        Assert.Throws<DomainException>(() => NationalId.Create("12345678901"));
    }

    [Fact]
    public void PhoneNumber_is_normalized_to_E164()
        => Assert.Equal("+905321234567", PhoneNumber.Create("(0532) 123 45 67").Value);

    [Fact]
    public void Address_requires_a_5_digit_postal_code()
        => Assert.Throws<DomainException>(() => Address.Create("Ankara", "Çankaya", "Atatürk Blv.", "6500"));
}
