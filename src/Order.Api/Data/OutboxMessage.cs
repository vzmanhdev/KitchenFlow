using System.Text.Json;
using KitchenFlow.Contracts;

namespace Order.Api.Data;

public sealed class OutboxMessage
{
    public Guid Id { get; init; }
    public Guid OrderId { get; init; }
    public required string Type { get; init; }
    public int Version { get; init; } = 1;
    public required string Exchange { get; init; }
    public required string RoutingKey { get; init; }
    public required string Payload { get; init; }
    public string? CorrelationId { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public DateTime NextAttemptAtUtc { get; set; }
    public int Attempts { get; set; }
    public DateTime? SentAtUtc { get; set; }

    public static OutboxMessage From(OrderCreatedMessage message) => new()
    {
        Id = message.MessageId,
        OrderId = message.OrderId,
        Type = nameof(OrderCreatedMessage),
        Exchange = "",
        RoutingKey = OrderMessaging.Queue,
        Payload = JsonSerializer.Serialize(message, OrderMessaging.Json),
        CorrelationId = message.CorrelationId,
        CreatedAtUtc = message.CreatedAt,
        NextAttemptAtUtc = message.CreatedAt
    };

    public static OutboxMessage From(OrderStatusChangedV1 message) => new()
    {
        Id = message.EventId,
        OrderId = message.OrderId,
        Type = nameof(OrderStatusChangedV1),
        Version = message.Version,
        Exchange = OrderStatusChangedV1.Exchange,
        RoutingKey = OrderStatusChangedV1.RoutingKey,
        Payload = JsonSerializer.Serialize(message, OrderMessaging.Json),
        CorrelationId = message.CorrelationId,
        CreatedAtUtc = message.OccurredAtUtc,
        NextAttemptAtUtc = message.OccurredAtUtc
    };
}
