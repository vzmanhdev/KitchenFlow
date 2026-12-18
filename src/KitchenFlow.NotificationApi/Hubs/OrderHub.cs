using Microsoft.AspNetCore.SignalR;

namespace KitchenFlow.NotificationApi.Hubs;

public sealed class OrderHub(ILogger<OrderHub> logger) : Hub
{
    private const string Subscription = "WatchedOrder";

    public static string GroupName(Guid orderId) => $"order:{orderId:D}";

    public override Task OnConnectedAsync()
    {
        logger.LogInformation("Connected {ConnectionId}", Context.ConnectionId);
        return base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        // SignalR drops group membership when the connection closes.
        logger.LogInformation(exception, "Disconnected {ConnectionId}", Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }

    public async Task WatchOrder(Guid orderId)
    {
        if (orderId == Guid.Empty)
            throw new HubException("A non-empty order ID is required.");

        if (Context.Items.TryGetValue(Subscription, out var current) && current is Guid previous)
        {
            if (previous == orderId) return;
            await UnwatchOrder(previous);
        }
        await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(orderId), Context.ConnectionAborted);
        Context.Items[Subscription] = orderId;
        logger.LogInformation("{ConnectionId} watching {OrderId}", Context.ConnectionId, orderId);
    }

    public async Task UnwatchOrder(Guid orderId)
    {
        if (!Context.Items.TryGetValue(Subscription, out var current) || !orderId.Equals(current)) return;

        await Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName(orderId), Context.ConnectionAborted);
        Context.Items.Remove(Subscription);
        logger.LogInformation("{ConnectionId} left {OrderId}", Context.ConnectionId, orderId);
    }
}
