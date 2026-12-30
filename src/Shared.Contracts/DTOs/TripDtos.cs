using System.ComponentModel.DataAnnotations;

namespace Shared.Contracts.DTOs;

public sealed record CreateTripRequest
{
    [Required(ErrorMessage = "passengerId là bắt buộc.")]
    public string PassengerId { get; init; } = string.Empty;

    [Required(ErrorMessage = "pickupLocation là bắt buộc.")]
    public string PickupLocation { get; init; } = string.Empty;

    public string? DropoffLocation { get; init; }

    public string? Destination { get; init; }

    public string ResolveDropoffLocation() =>
        !string.IsNullOrWhiteSpace(DropoffLocation) ? DropoffLocation.Trim() : (Destination?.Trim() ?? string.Empty);
}

public sealed record UpdateTripStatusRequest
{
    [Required(ErrorMessage = "status là bắt buộc.")]
    public string Status { get; init; } = string.Empty;
}

public sealed record TripEventResponse
{
    public Guid Id { get; init; }
    public Guid TripId { get; init; }
    public string OldStatus { get; init; } = string.Empty;
    public string NewStatus { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
}

public sealed record TripResponse
{
    public Guid Id { get; init; }
    public string PassengerId { get; init; } = string.Empty;
    public string? PassengerName { get; init; }
    public string? PassengerPhone { get; init; }
    public string? DriverId { get; init; }
    public string? DriverName { get; init; }
    public string? DriverPhone { get; init; }
    public string? VehiclePlate { get; init; }
    public string PickupLocation { get; init; } = string.Empty;
    public string DropoffLocation { get; init; } = string.Empty;
    public string Destination => DropoffLocation;
    public string Status { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
    public DateTime? UpdatedAt { get; init; }
    public IReadOnlyList<TripEventResponse>? Events { get; init; }
}

public sealed record DriverResponse
{
    public string Id { get; init; } = string.Empty;
    public string FullName { get; init; } = string.Empty;
    public string Phone { get; init; } = string.Empty;
    public string VehiclePlate { get; init; } = string.Empty;
    public string VehicleType { get; init; } = string.Empty;
    public bool IsAvailable { get; init; }
    public DateTime LastAssignedAt { get; init; }
    public DateTime CreatedAt { get; init; }
    public Guid? ActiveTripId { get; init; }
    public string? ActiveTripStatus { get; init; }
}

public sealed record CreateDriverRequest
{
    public string? Id { get; init; }

    [Required(ErrorMessage = "fullName là bắt buộc.")]
    public string FullName { get; init; } = string.Empty;

    [Required(ErrorMessage = "phone là bắt buộc.")]
    public string Phone { get; init; } = string.Empty;

    [Required(ErrorMessage = "vehiclePlate là bắt buộc.")]
    public string VehiclePlate { get; init; } = string.Empty;

    [Required(ErrorMessage = "vehicleType là bắt buộc.")]
    public string VehicleType { get; init; } = string.Empty;

    public bool IsAvailable { get; init; } = true;
}

public sealed record UpdateDriverRequest
{
    [Required(ErrorMessage = "fullName là bắt buộc.")]
    public string FullName { get; init; } = string.Empty;

    [Required(ErrorMessage = "phone là bắt buộc.")]
    public string Phone { get; init; } = string.Empty;

    [Required(ErrorMessage = "vehiclePlate là bắt buộc.")]
    public string VehiclePlate { get; init; } = string.Empty;

    [Required(ErrorMessage = "vehicleType là bắt buộc.")]
    public string VehicleType { get; init; } = string.Empty;

    public bool IsAvailable { get; init; } = true;
}

public sealed record UpdateDriverAvailabilityRequest
{
    public bool IsAvailable { get; init; }
}

public sealed record UserResponse
{
    public string Id { get; init; } = string.Empty;
    public string FullName { get; init; } = string.Empty;
    public string Phone { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
    public int TotalTrips { get; init; }
}

public sealed record CreateUserRequest
{
    public string? Id { get; init; }

    [Required(ErrorMessage = "fullName là bắt buộc.")]
    public string FullName { get; init; } = string.Empty;

    [Required(ErrorMessage = "phone là bắt buộc.")]
    public string Phone { get; init; } = string.Empty;

    [Required(ErrorMessage = "email là bắt buộc.")]
    [EmailAddress(ErrorMessage = "email không hợp lệ.")]
    public string Email { get; init; } = string.Empty;
}

public sealed record UpdateUserRequest
{
    [Required(ErrorMessage = "fullName là bắt buộc.")]
    public string FullName { get; init; } = string.Empty;

    [Required(ErrorMessage = "phone là bắt buộc.")]
    public string Phone { get; init; } = string.Empty;

    [Required(ErrorMessage = "email là bắt buộc.")]
    [EmailAddress(ErrorMessage = "email không hợp lệ.")]
    public string Email { get; init; } = string.Empty;
}
