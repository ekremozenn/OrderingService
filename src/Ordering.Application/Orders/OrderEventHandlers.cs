using Microsoft.EntityFrameworkCore;
using Ordering.Application.Abstractions.Data;
using Ordering.Application.Abstractions.Messaging;
using Ordering.Domain.Customers;
using Ordering.Domain.Orders;

namespace Ordering.Application.Orders;

/// <summary>Side effects live in event handlers, so the aggregates stay free of infrastructure.</summary>
public sealed class SendWelcomeEmail(INotificationSender notifications) : IDomainEventHandler<CustomerRegistered>
{
    public Task Handle(CustomerRegistered e, CancellationToken ct)
        => notifications.SendAsync(e.Email, "Hoş geldiniz! Hesabınız oluşturuldu.", ct);
}

public sealed class SendOrderConfirmation(IReadDbContext db, INotificationSender notifications) : IDomainEventHandler<OrderPlaced>
{
    public async Task Handle(OrderPlaced e, CancellationToken ct)
    {
        var email = await db.Customers.Where(c => c.Id == e.CustomerId).Select(c => c.Email).SingleAsync(ct);
        await notifications.SendAsync(email, $"Siparişiniz alındı. Tutar: {e.Total}", ct);
    }
}

public sealed class StartRefundOnCancellation(INotificationSender notifications) : IDomainEventHandler<OrderCancelled>
{
    public Task Handle(OrderCancelled e, CancellationToken ct)
        => e.RefundRequired
            ? notifications.SendAsync("finance@shop.local", $"Refund required for order {e.OrderId.Value}", ct)
            : Task.CompletedTask;
}
