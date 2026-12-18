using System.Text;
using KitchenFlow.Contracts;
using KitchenFlow.Messaging;
using KitchenFlow.NotificationApi.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Memory;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace KitchenFlow.NotificationApi.Consumers;

public sealed class OrderStatusConsumer(IConfiguration config, IHubContext<OrderHub> hub, ILogger<OrderStatusConsumer> logger)
    : BackgroundService
{
    private const string Quarantine = OrderStatusChangedV1.NotificationQueue + ".dead";
    private static readonly int[] RetrySeconds = [2, 5, 10];
    private readonly ConnectionFactory factory = KitchenBroker.CreateFactory(config["RabbitMQ:Host"],
        config.GetValue("RabbitMQ:Port", 5672), config["RabbitMQ:User"], config["RabbitMQ:Password"]);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var processed = new MemoryCache(new MemoryCacheOptions { SizeLimit = 10000 });
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await SubscribeAsync(processed, stoppingToken);
                logger.LogWarning("Notification subscription lost");
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception error)
            {
                logger.LogWarning(error, "Notification consumer reconnecting in three seconds");
            }
            await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
        }
    }

    private async Task SubscribeAsync(IMemoryCache processed, CancellationToken token)
    {
        await using var connection = await factory.CreateConnectionAsync("kitchenflow-notifications", token);
        await using var channel = await connection.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), token);
        await KitchenBroker.DeclareStatusTopologyAsync(channel, token);
        await channel.QueueDeclareAsync(Quarantine, durable: true, exclusive: false, autoDelete: false,
            cancellationToken: token);
        await channel.BasicQosAsync(0, 1, false, token);

        var consumer = new AsyncEventingBasicConsumer(channel);
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        var deliveryToken = lifetime.Token;
        channel.ChannelShutdownAsync += (_, _) => { ended.TrySetResult(); return Task.CompletedTask; };
        consumer.UnregisteredAsync += (_, _) => { ended.TrySetResult(); return Task.CompletedTask; };
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            try
            {
                var change = StatusEvent.Parse(Encoding.UTF8.GetString(delivery.Body.Span));
                if (change is null || !await DeliverAsync(change, processed, deliveryToken))
                {
                    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(deliveryToken);
                    deadline.CancelAfter(TimeSpan.FromSeconds(5));
                    var properties = new BasicProperties
                    {
                        Persistent = true,
                        ContentType = delivery.BasicProperties.ContentType,
                        MessageId = delivery.BasicProperties.MessageId,
                        CorrelationId = delivery.BasicProperties.CorrelationId
                    };
                    await channel.BasicPublishAsync("", Quarantine, true, properties, delivery.Body, deadline.Token);
                    logger.LogWarning("Quarantined notification {MessageId}", properties.MessageId);
                }
                await channel.BasicAckAsync(delivery.DeliveryTag, false, deliveryToken);
            }
            catch (Exception error)
            {
                // Close the channel to return unacknowledged deliveries, including failed quarantine writes.
                logger.LogWarning(error, "Notification delivery {DeliveryTag} unsettled", delivery.DeliveryTag);
                ended.TrySetResult();
            }
        };
        try
        {
            await channel.BasicConsumeAsync(OrderStatusChangedV1.NotificationQueue, false, consumer, token);
            logger.LogInformation("Subscribed to {Queue}", OrderStatusChangedV1.NotificationQueue);
            await ended.Task.WaitAsync(token);
        }
        finally
        {
            await lifetime.CancelAsync();
        }
    }

    private async Task<bool> DeliverAsync(OrderStatusChangedV1 change, IMemoryCache processed, CancellationToken token)
    {
        if (processed.TryGetValue(change.EventId, out _))
        {
            logger.LogInformation("Skipped duplicate event {EventId} for order {OrderId}", change.EventId, change.OrderId);
            return true;
        }

        for (var attempt = 0; ; attempt++)
        {
            try
            {
                token.ThrowIfCancellationRequested();
                await hub.Clients.Group(OrderHub.GroupName(change.OrderId))
                    .SendAsync("OrderStatusChanged", change, token);
                logger.LogInformation("Processed event {EventId} for order {OrderId} status {Status} correlation {CorrelationId}",
                    change.EventId, change.OrderId, change.Status, change.CorrelationId);
                processed.Set(change.EventId, true, new MemoryCacheEntryOptions
                {
                    Size = 1, AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1)
                });
                return true;
            }
            catch (Exception error) when (!token.IsCancellationRequested)
            {
                logger.LogWarning(error, "Failed notification {EventId} on attempt {Attempt}", change.EventId, attempt + 1);
                if (attempt == RetrySeconds.Length)
                    return false;
                await Task.Delay(TimeSpan.FromSeconds(RetrySeconds[attempt]), token);
            }
        }
    }
}
