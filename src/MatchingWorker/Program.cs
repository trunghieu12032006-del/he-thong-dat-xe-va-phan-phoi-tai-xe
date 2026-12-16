using MatchingWorker;
using MatchingWorker.Data;
using Microsoft.EntityFrameworkCore;
using Shared.Contracts.Data;
using Shared.Contracts.Messaging;

var builder = Host.CreateApplicationBuilder(args);

var rawConnectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Data Source=ridehailing.db";
var resolvedConnectionString = DatabasePathHelper.ResolveSqliteConnectionString(rawConnectionString);

builder.Services.Configure<RabbitMqSettings>(builder.Configuration.GetSection("RabbitMQ"));
builder.Services.AddDbContext<MatchingDbContext>(options =>
    options.UseSqlite(resolvedConnectionString));
builder.Services.AddHostedService<Worker>();

var host = builder.Build();

using (var scope = host.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<MatchingDbContext>();
    await MatchingDbContext.EnsureInitializedAsync(db);
}

host.Run();
