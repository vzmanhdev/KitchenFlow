using System.Text.Json;
using KitchenFlow.Contracts;

var message = new OrderCreatedMessage(Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow, "test");
var bytes = JsonSerializer.SerializeToUtf8Bytes(message, OrderMessaging.Json);
using var document = JsonDocument.Parse(bytes);
var json = document.RootElement;
if (json.GetProperty("messageId").GetGuid() != message.MessageId
    || json.GetProperty("orderId").GetGuid() != message.OrderId
    || json.GetProperty("createdAt").GetDateTime() != message.CreatedAt
    || json.GetProperty("correlationId").GetString() != message.CorrelationId
    || JsonSerializer.Deserialize<OrderCreatedMessage>(bytes, OrderMessaging.Json) != message)
    throw new InvalidOperationException("OrderCreatedMessage wire contract changed.");

Console.WriteLine("PASS: OrderCreatedMessage JSON contract");

var changed = new OrderStatusChangedV1(Guid.NewGuid(), message.OrderId, "Pending", "Preparing",
    message.CreatedAt, message.CorrelationId);
var eventBytes = JsonSerializer.SerializeToUtf8Bytes(changed, OrderMessaging.Json);
using var eventDocument = JsonDocument.Parse(eventBytes);
var statusEvent = eventDocument.RootElement;
if (statusEvent.GetProperty("eventId").GetGuid() != changed.EventId
    || statusEvent.GetProperty("orderId").GetGuid() != changed.OrderId
    || statusEvent.GetProperty("previousStatus").GetString() != "Pending"
    || statusEvent.GetProperty("status").GetString() != "Preparing"
    || statusEvent.GetProperty("occurredAtUtc").GetDateTime() != changed.OccurredAtUtc
    || statusEvent.GetProperty("correlationId").GetString() != changed.CorrelationId
    || statusEvent.GetProperty("version").GetInt32() != 1
    || JsonSerializer.Deserialize<OrderStatusChangedV1>(eventBytes, OrderMessaging.Json) != changed)
    throw new InvalidOperationException("OrderStatusChangedV1 wire contract changed.");

Console.WriteLine("PASS: OrderStatusChangedV1 JSON contract");
