using Microsoft.EntityFrameworkCore;
using Order.Api.Data;

namespace Order.Api.Messaging;

public sealed class OutboxDispatcher(IServiceScopeFactory scopes, OrderPublisher publisher,
    ILogger<OutboxDispatcher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (await DispatchNextAsync(stoppingToken))
                    continue;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Outbox dispatch interrupted; uncommitted messages will be retried");
            }
            await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
        }
    }

    private async Task<bool> DispatchNextAsync(CancellationToken token)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OrderDbContext>();
        var now = DateTime.UtcNow;
        var message = await db.OutboxMessages
            .Where(x => x.SentAtUtc == null && x.NextAttemptAtUtc <= now)
            .OrderBy(x => x.NextAttemptAtUtc).ThenBy(x => x.CreatedAtUtc).ThenBy(x => x.Id)
            .FirstOrDefaultAsync(token);
        if (message is null)
            return false;

        message.Attempts++;
        try
        {
            await publisher.PublishAsync(message, token);
            logger.LogInformation("Broker accepted outbox message {MessageId} for order {OrderId}",
                message.Id, message.OrderId);
            message.SentAtUtc = DateTime.UtcNow;
        }
        catch (Exception exception) when (!token.IsCancellationRequested)
        {
            var delay = TimeSpan.FromSeconds(Math.Min(60, 1 << Math.Min(message.Attempts, 6)));
            message.NextAttemptAtUtc = DateTime.UtcNow + delay;
            logger.LogWarning(exception,
                "RabbitMQ did not confirm outbox message {MessageId} for order {OrderId} on attempt {Attempt}; retry at {RetryAt}",
                message.Id, message.OrderId, message.Attempts, message.NextAttemptAtUtc);
        }

        await db.SaveChangesAsync(token);
        if (message.SentAtUtc is not null)
            logger.LogInformation("RabbitMQ confirmed message {MessageId} for order {OrderId} on attempt {Attempt}",
                message.Id, message.OrderId, message.Attempts);
        // Give the broker a brief pause after failure even if more rows are due.
        return message.SentAtUtc is not null;
    }
}
