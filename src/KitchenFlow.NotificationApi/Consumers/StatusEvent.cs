using System.Text.Json;
using KitchenFlow.Contracts;

namespace KitchenFlow.NotificationApi.Consumers;

public static class StatusEvent
{
    public static OrderStatusChangedV1? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            // Version is a computed property on the shared record. Check the wire value before binding.
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("version", out var version)
                || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number) || number != 1)
                return null;

            var change = root.Deserialize<OrderStatusChangedV1>(OrderMessaging.Json);
            if (change is null || change.OrderId == Guid.Empty || change.EventId == Guid.Empty
                || change.OccurredAtUtc.Kind != DateTimeKind.Utc)
                return null;

            return (change.PreviousStatus, change.Status) switch
            {
                ("Pending", "Preparing" or "Cancelled") or ("Preparing", "Ready") => change,
                _ => null
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
