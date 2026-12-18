using KitchenFlow.NotificationApi.Consumers;
using KitchenFlow.NotificationApi.Hubs;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSignalR();
builder.Services.AddHostedService<OrderStatusConsumer>();
var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/track", (IWebHostEnvironment env) => Results.File(Path.Combine(env.WebRootPath, "index.html"), "text/html"));
app.MapGet("/config", () => new { orderApiUrl = app.Configuration["PublicOrderApiUrl"] ?? "http://localhost:5080" });
app.MapHub<OrderHub>("/hubs/orders");
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.Run();
