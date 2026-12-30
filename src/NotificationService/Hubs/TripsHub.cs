using Microsoft.AspNetCore.SignalR;

namespace NotificationService.Hubs;

public class TripsHub : Hub
{
    private readonly ILogger<TripsHub> _logger;

    public TripsHub(ILogger<TripsHub> logger)
    {
        _logger = logger;
    }

    public async Task JoinPassengerGroup(string passengerId)
    {
        var groupName = $"passenger:{passengerId}";
        await Groups.AddToGroupAsync(Context.ConnectionId, groupName);
        _logger.LogInformation("Client {ConnectionId} đã tham gia nhóm {Group}", Context.ConnectionId, groupName);
    }

    public async Task JoinTripGroup(string tripId)
    {
        var groupName = $"trip:{tripId}";
        await Groups.AddToGroupAsync(Context.ConnectionId, groupName);
        _logger.LogInformation("Client {ConnectionId} đã tham gia nhóm {Group}", Context.ConnectionId, groupName);
    }

    public async Task JoinDashboardGroup()
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, "dashboard");
        _logger.LogInformation("Client {ConnectionId} đã tham gia nhóm dashboard", Context.ConnectionId);
    }
}
