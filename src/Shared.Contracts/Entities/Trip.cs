using Shared.Contracts.Enums;

namespace Shared.Contracts.Entities;

public class Trip
{
    public Guid Id { get; set; }
    public string PassengerId { get; set; } = string.Empty;
    public string? DriverId { get; set; }
    public string PickupLocation { get; set; } = string.Empty;
    public string DropoffLocation { get; set; } = string.Empty;
    public TripStatus Status { get; set; } = TripStatus.Requested;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}
