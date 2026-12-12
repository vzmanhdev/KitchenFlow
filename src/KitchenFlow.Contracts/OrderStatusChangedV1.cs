namespace KitchenFlow.Contracts;

public sealed record OrderStatusChangedV1(Guid EventId, Guid OrderId, string PreviousStatus, string Status,
    DateTime OccurredAtUtc, string? CorrelationId)
{
    public const string Exchange = "kitchen.events";
    public const string RoutingKey = "order.status.changed.v1";
    public const string NotificationQueue = "kitchen.notifications.order-status";
    public int Version => 1;
}
