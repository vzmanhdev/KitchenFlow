using KitchenFlow.NotificationApi.Consumers;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHostedService<OrderStatusConsumer>();
var app = builder.Build();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.Run();
