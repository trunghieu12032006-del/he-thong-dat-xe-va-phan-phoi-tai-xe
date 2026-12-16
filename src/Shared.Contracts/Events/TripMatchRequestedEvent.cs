namespace Shared.Contracts.Events;

public sealed record TripMatchRequestedEvent
{
    public Guid TripId { get; init; }
    public string PassengerId { get; init; } = string.Empty;
    public string PickupLocation { get; init; } = string.Empty;
    public string DropoffLocation { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
}
