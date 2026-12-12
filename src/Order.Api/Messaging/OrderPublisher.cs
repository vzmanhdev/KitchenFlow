using System.Text;
using KitchenFlow.Messaging;
using Order.Api.Data;
using RabbitMQ.Client;

namespace Order.Api.Messaging;

// The single outbox dispatcher owns and uses this publisher sequentially.
public sealed class OrderPublisher(IConfiguration config, ILogger<OrderPublisher> logger) : IAsyncDisposable
{
    private readonly ConnectionFactory factory = KitchenBroker.CreateFactory(config["RabbitMQ:Host"],
        config.GetValue("RabbitMQ:Port", 5672), config["RabbitMQ:User"], config["RabbitMQ:Password"]);
    private IConnection? connection;
    private IChannel? channel;

    public async Task PublishAsync(OutboxMessage message, CancellationToken stoppingToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        var token = deadline.Token;
        try
        {
            if (channel is not { IsOpen: true })
            {
                await DisposeAsync();
                connection = await factory.CreateConnectionAsync("kitchenflow-outbox", token);
                channel = await connection.CreateChannelAsync(new CreateChannelOptions(
                    publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), token);
                await KitchenBroker.DeclareQueuesAsync(channel, token);
                await KitchenBroker.DeclareStatusTopologyAsync(channel, token);
                logger.LogInformation("Outbox publisher connected to RabbitMQ");
            }

            var properties = new BasicProperties
            {
                Persistent = true,
                ContentType = "application/json",
                MessageId = message.Id.ToString(),
                CorrelationId = message.CorrelationId,
                Type = message.Type
            };
            await channel.BasicPublishAsync(message.Exchange, message.RoutingKey, mandatory: true, properties,
                Encoding.UTF8.GetBytes(message.Payload), token);
        }
        catch
        {
            try { await DisposeAsync(); }
            catch (Exception exception) { logger.LogWarning(exception, "Could not close RabbitMQ publisher"); }
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        var oldChannel = channel;
        var oldConnection = connection;
        channel = null;
        connection = null;
        try
        {
            if (oldChannel is not null)
                await oldChannel.DisposeAsync();
        }
        finally
        {
            if (oldConnection is not null)
                await oldConnection.DisposeAsync();
        }
    }
}
