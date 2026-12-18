using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Order.Api.Data;
using Order.Api.Endpoints;
using Order.Api.Messaging;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
    policy.WithOrigins(builder.Configuration["TrackingOrigin"] ?? "http://localhost:5090").WithMethods("GET")));
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Services.AddSingleton<OrderPublisher>();
builder.Services.AddHostedService<OutboxDispatcher>();
builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = false);
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddDbContext<OrderDbContext>(o => o.UseNpgsql(
    builder.Configuration.GetConnectionString("Orders")
    ?? throw new InvalidOperationException("Set ConnectionStrings__Orders.")));
var app = builder.Build();
app.UseCors();
if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<OrderDbContext>().SeedDevelopmentAsync();
}
app.MapOrderEndpoints();
app.Run();

