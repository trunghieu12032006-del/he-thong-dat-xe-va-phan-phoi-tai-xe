namespace Shared.Contracts.Events;

public sealed record TripStatusChangedEvent
{
    public Guid TripId { get; init; }
    public string PassengerId { get; init; } = string.Empty;
    public string? DriverId { get; init; }
    public string? DriverName { get; init; }
    public string? VehiclePlate { get; init; }
    public string OldStatus { get; init; } = string.Empty;
    public string NewStatus { get; init; } = string.Empty;
    public DateTime UpdatedAt { get; init; }
    public string Message { get; init; } = string.Empty;
    public bool NoDriverAvailable { get; init; }
}
