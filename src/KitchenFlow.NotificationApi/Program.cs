using KitchenFlow.NotificationApi.Consumers;
using KitchenFlow.NotificationApi.Hubs;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSignalR();
builder.Services.AddHostedService<OrderStatusConsumer>();
var app = builder.Build();
app.MapHub<OrderHub>("/hubs/orders");
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.Run();
