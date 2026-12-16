using NotificationService.Hubs;
using NotificationService.Services;
using Shared.Contracts.Messaging;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<RabbitMqSettings>(builder.Configuration.GetSection("RabbitMQ"));
builder.Services.AddSignalR();
builder.Services.AddHostedService<RabbitMqNotificationConsumer>();

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.SetIsOriginAllowed(_ => true)
              .AllowAnyMethod()
              .AllowAnyHeader()
              .AllowCredentials();
    });
});

var app = builder.Build();

app.UseCors();

app.MapGet("/", () => Results.Ok(new
{
    service = "NotificationService",
    signalRHub = "/hubs/trips",
    status = "Running"
}));

app.MapHub<TripsHub>("/hubs/trips");

app.Run();
