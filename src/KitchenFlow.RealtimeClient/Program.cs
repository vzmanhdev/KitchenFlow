using System.Net.Http.Json;
using System.Threading.Channels;
using KitchenFlow.Contracts;
using Microsoft.AspNetCore.SignalR.Client;

Guid id = default;
if (args.Length > 1 || args.Length == 1 && (!Guid.TryParse(args[0], out id) || id == Guid.Empty))
{
    Console.Error.WriteLine("Usage: KitchenFlow.RealtimeClient [order-guid]");
    return 2;
}

var orderUrl = Environment.GetEnvironmentVariable("ORDER_API_URL") ?? "http://localhost:5080";
var notificationUrl = Environment.GetEnvironmentVariable("NOTIFICATION_API_URL") ?? "http://localhost:5090";
using var http = new HttpClient { BaseAddress = new Uri(orderUrl), Timeout = TimeSpan.FromSeconds(10) };
using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
var token = timeout.Token;
Console.CancelKeyPress += (_, e) => { e.Cancel = true; timeout.Cancel(); };

await using var hub = new HubConnectionBuilder()
    .WithUrl(notificationUrl.TrimEnd('/') + "/hubs/orders")
    .WithAutomaticReconnect()
    .Build();

// Serialize reads. One pending refresh covers every signal received during a GET.
var refresh = Channel.CreateBounded<bool>(1);
var rejoin = 1;
hub.On<OrderStatusChangedV1>("OrderStatusChanged", change =>
{
    if (change.OrderId != id) return;
    Console.WriteLine($"OrderStatusChanged {change.OrderId} {change.Status} event={change.EventId}");
    refresh.Writer.TryWrite(true);
});
hub.Reconnecting += _ =>
{
    Console.WriteLine("Reconnecting");
    return Task.CompletedTask;
};
hub.Reconnected += _ =>
{
    Interlocked.Exchange(ref rejoin, 1);
    refresh.Writer.TryWrite(true);
    return Task.CompletedTask;
};
hub.Closed += _ =>
{
    refresh.Writer.TryComplete();
    return Task.CompletedTask;
};

try
{
    await hub.StartAsync(token);
    Console.WriteLine($"Connected {hub.ConnectionId}");
    if (args.Length == 0)
    {
        var sample = new { customerId = 1, items = new[] { new { menuItemId = 1, quantity = 2 } } };
        using var response = await http.PostAsJsonAsync("/orders", sample, token);
        response.EnsureSuccessStatusCode();
        var created = await ReadOrder(response, token);
        id = created.Id;
        Console.WriteLine($"POST /orders {id} {created.Status}");
    }

    refresh.Writer.TryWrite(true);
    await foreach (var _ in refresh.Reader.ReadAllAsync(token))
    {
        if (hub.State != HubConnectionState.Connected) continue;
        try
        {
            if (Interlocked.Exchange(ref rejoin, 0) == 1)
            {
                await hub.InvokeAsync("WatchOrder", id, token);
                Console.WriteLine($"WatchOrder {id}");
            }
            using var response = await http.GetAsync($"/orders/{id}", token);
            if ((int)response.StatusCode >= 500)
            {
                Console.Error.WriteLine($"GET {response.StatusCode}, retrying");
                await Task.Delay(2000, token);
                refresh.Writer.TryWrite(true);
                continue;
            }
            response.EnsureSuccessStatusCode();
            var order = await ReadOrder(response, token);
            Console.WriteLine($"GET /orders/{id} {order.Status}");
            if (order.Status is "Ready" or "Cancelled")
            {
                await hub.InvokeAsync("UnwatchOrder", id, token);
                return 0;
            }
        }
        catch (Exception) when (hub.State == HubConnectionState.Reconnecting || Volatile.Read(ref rejoin) == 1)
        {
            // Reconnected schedules a fresh subscription and snapshot.
        }
    }
    Console.Error.WriteLine("Connection closed before final status.");
}
catch (Exception error)
{
    Console.Error.WriteLine(token.IsCancellationRequested ? "Cancelled or timed out." : error.Message);
}
return 1;

static async Task<Order> ReadOrder(HttpResponseMessage response, CancellationToken token) =>
    await response.Content.ReadFromJsonAsync<Order>(token)
    ?? throw new InvalidDataException("Missing order response.");

record Order(Guid Id, string Status);
