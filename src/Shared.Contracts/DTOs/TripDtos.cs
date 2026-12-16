using System.ComponentModel.DataAnnotations;

namespace Shared.Contracts.DTOs;

public sealed record CreateTripRequest
{
    [Required(ErrorMessage = "passengerId là bắt buộc.")]
    public string PassengerId { get; init; } = string.Empty;

    [Required(ErrorMessage = "pickupLocation là bắt buộc.")]
    public string PickupLocation { get; init; } = string.Empty;

    [Required(ErrorMessage = "dropoffLocation là bắt buộc.")]
    public string DropoffLocation { get; init; } = string.Empty;
}

public sealed record UpdateTripStatusRequest
{
    [Required(ErrorMessage = "status là bắt buộc.")]
    public string Status { get; init; } = string.Empty;
}

public sealed record TripResponse
{
    public Guid Id { get; init; }
    public string PassengerId { get; init; } = string.Empty;
    public string? DriverId { get; init; }
    public string? DriverName { get; init; }
    public string? VehiclePlate { get; init; }
    public string PickupLocation { get; init; } = string.Empty;
    public string DropoffLocation { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
    public DateTime? UpdatedAt { get; init; }
}

public sealed record DriverResponse
{
    public string Id { get; init; } = string.Empty;
    public string FullName { get; init; } = string.Empty;
    public string VehiclePlate { get; init; } = string.Empty;
    public string VehicleType { get; init; } = string.Empty;
    public bool IsAvailable { get; init; }
    public DateTime LastAssignedAt { get; init; }
}
