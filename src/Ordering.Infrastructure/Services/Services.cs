using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Ordering.Application.Abstractions.Data;

namespace Ordering.Infrastructure.Services;

internal sealed class SystemClock(TimeProvider time) : IClock
{
    public DateTime UtcNow => time.GetUtcNow().UtcDateTime;
}

/// <summary>
/// Development notification sender: logs and keeps the last messages in memory.
/// Replace with an e-mail/SMS provider in production.
/// </summary>
public sealed class InMemoryNotificationSender(ILogger<InMemoryNotificationSender> logger) : INotificationSender
{
    private readonly ConcurrentQueue<(string Recipient, string Message)> _sent = new();

    public IReadOnlyCollection<(string Recipient, string Message)> Sent => _sent;

    public Task SendAsync(string recipient, string message, CancellationToken ct)
    {
        _sent.Enqueue((recipient, message));
        while (_sent.Count > 1000) _sent.TryDequeue(out _);
        logger.LogInformation("Notification sent to {Recipient}", recipient);
        return Task.CompletedTask;
    }
}
