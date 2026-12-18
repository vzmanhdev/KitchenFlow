using System.Text.Json;
using KitchenFlow.Contracts;
using KitchenFlow.NotificationApi.Consumers;
using KitchenFlow.NotificationApi.Hubs;

var change = new OrderStatusChangedV1(Guid.NewGuid(), Guid.NewGuid(), "Pending", "Preparing", DateTime.UtcNow, "test");
var json = JsonSerializer.Serialize(change, OrderMessaging.Json);
if (StatusEvent.Parse(json) != change)
    throw new Exception("Valid event rejected");
foreach (var invalid in new[] { "{", "null", "{}", json.Replace("Preparing", "Ready"),
    json.Replace("\"version\":1", "\"version\":2"), json.Replace(change.EventId.ToString(), Guid.Empty.ToString()) })
{
    if (StatusEvent.Parse(invalid) != null)
        throw new Exception($"Invalid event accepted: {invalid}");
}
Console.WriteLine("PASS event validation and version checks");
if (OrderHub.GroupName(change.OrderId) != $"order:{change.OrderId:D}")
    throw new Exception("Invalid group key");
