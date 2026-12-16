using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shared.Contracts.DTOs;
using Shared.Contracts.Entities;
using Shared.Contracts.Enums;
using Shared.Contracts.Events;
using TripApi.Data;
using TripApi.Services;

namespace TripApi.Controllers;

[ApiController]
[Route("trips")]
public class TripsController : ControllerBase
{
    private readonly RideHailingDbContext _db;
    private readonly IRabbitMqPublisher _publisher;
    private readonly ILogger<TripsController> _logger;

    public TripsController(
        RideHailingDbContext db,
        IRabbitMqPublisher publisher,
        ILogger<TripsController> logger)
    {
        _db = db;
        _publisher = publisher;
        _logger = logger;
    }

    /// <summary>
    /// POST /trips: Tạo yêu cầu chuyến xe mới và đẩy yêu cầu ghép tài xế vào RabbitMQ.
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<TripResponse>> CreateTrip([FromBody] CreateTripRequest request)
    {
        var trip = new Trip
        {
            Id = Guid.NewGuid(),
            PassengerId = request.PassengerId.Trim(),
            PickupLocation = request.PickupLocation.Trim(),
            DropoffLocation = request.DropoffLocation.Trim(),
            Status = TripStatus.Requested,
            CreatedAt = DateTime.UtcNow
        };

        _db.Trips.Add(trip);
        await _db.SaveChangesAsync();

        var matchEvent = new TripMatchRequestedEvent
        {
            TripId = trip.Id,
            PassengerId = trip.PassengerId,
            PickupLocation = trip.PickupLocation,
            DropoffLocation = trip.DropoffLocation,
            CreatedAt = trip.CreatedAt
        };

        _publisher.PublishTripMatchRequested(matchEvent);

        _logger.LogInformation("Tạo chuyến xe {TripId} cho hành khách {PassengerId}", trip.Id, trip.PassengerId);

        var response = await BuildTripResponseAsync(trip);
        return CreatedAtAction(nameof(GetTripById), new { id = trip.Id }, response);
    }

    /// <summary>
    /// GET /trips/{id}: Xem chi tiết chuyến xe (bao gồm tài xế được gán và trạng thái hiện tại).
    /// </summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<TripResponse>> GetTripById(Guid id)
    {
        var trip = await _db.Trips.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
        if (trip is null)
        {
            return NotFound(new { message = $"Không tìm thấy chuyến xe với ID {id}." });
        }

        return Ok(await BuildTripResponseAsync(trip));
    }

    /// <summary>
    /// GET /users/{userId}/trips: Tra cứu lịch sử chuyến xe của một hành khách.
    /// </summary>
    [HttpGet("/users/{userId}/trips")]
    public async Task<ActionResult<IEnumerable<TripResponse>>> GetTripsByUser(string userId)
    {
        var trips = await _db.Trips
            .AsNoTracking()
            .Where(t => t.PassengerId == userId)
            .OrderByDescending(t => t.CreatedAt)
            .ToListAsync();

        var driverIds = trips
            .Where(t => !string.IsNullOrEmpty(t.DriverId))
            .Select(t => t.DriverId!)
            .Distinct()
            .ToList();

        var drivers = await _db.Drivers
            .AsNoTracking()
            .Where(d => driverIds.Contains(d.Id))
            .ToDictionaryAsync(d => d.Id);

        var result = trips.Select(t =>
        {
            drivers.TryGetValue(t.DriverId ?? string.Empty, out var drv);
            return new TripResponse
            {
                Id = t.Id,
                PassengerId = t.PassengerId,
                DriverId = t.DriverId,
                DriverName = drv?.FullName,
                VehiclePlate = drv?.VehiclePlate,
                PickupLocation = t.PickupLocation,
                DropoffLocation = t.DropoffLocation,
                Status = t.Status.ToString(),
                CreatedAt = t.CreatedAt,
                UpdatedAt = t.UpdatedAt
            };
        });

        return Ok(result);
    }

    /// <summary>
    /// PATCH /trips/{id}/status: Cập nhật trạng thái chuyến xe và phát sự kiện thay đổi trạng thái.
    /// </summary>
    [HttpPatch("{id:guid}/status")]
    public async Task<ActionResult<TripResponse>> UpdateTripStatus(Guid id, [FromBody] UpdateTripStatusRequest request)
    {
        if (!Enum.TryParse<TripStatus>(request.Status, ignoreCase: true, out var nextStatus))
        {
            return BadRequest(new
            {
                message = $"Trạng thái '{request.Status}' không hợp lệ. Các giá trị hợp lệ: Requested, Matched, InProgress, Completed, Cancelled."
            });
        }

        var trip = await _db.Trips.FirstOrDefaultAsync(t => t.Id == id);
        if (trip is null)
        {
            return NotFound(new { message = $"Không tìm thấy chuyến xe với ID {id}." });
        }

        var oldStatus = trip.Status;
        if (!TripStatusTransitions.IsValidTransition(oldStatus, nextStatus))
        {
            return BadRequest(new
            {
                message = $"Không thể chuyển trạng thái từ '{oldStatus}' sang '{nextStatus}'. Trạng thái tiếp theo hợp lệ: {TripStatusTransitions.GetAllowedTransitionsDescription(oldStatus)}"
            });
        }

        trip.Status = nextStatus;
        trip.UpdatedAt = DateTime.UtcNow;

        Driver? assignedDriver = null;
        if (!string.IsNullOrEmpty(trip.DriverId))
        {
            assignedDriver = await _db.Drivers.FirstOrDefaultAsync(d => d.Id == trip.DriverId);

            // Giải phóng tài xế về trạng thái sẵn sàng khi chuyến đi hoàn thành hoặc bị hủy
            if (assignedDriver is not null && (nextStatus == TripStatus.Completed || nextStatus == TripStatus.Cancelled))
            {
                assignedDriver.IsAvailable = true;
            }
        }

        await _db.SaveChangesAsync();

        var statusEvent = new TripStatusChangedEvent
        {
            TripId = trip.Id,
            PassengerId = trip.PassengerId,
            DriverId = trip.DriverId,
            DriverName = assignedDriver?.FullName,
            OldStatus = oldStatus.ToString(),
            NewStatus = nextStatus.ToString(),
            UpdatedAt = trip.UpdatedAt.Value,
            Message = $"Chuyến xe {trip.Id} đã chuyển trạng thái từ {oldStatus} sang {nextStatus}."
        };

        _publisher.PublishTripStatusChanged(statusEvent);

        return Ok(await BuildTripResponseAsync(trip));
    }

    private async Task<TripResponse> BuildTripResponseAsync(Trip trip)
    {
        Driver? driver = null;
        if (!string.IsNullOrEmpty(trip.DriverId))
        {
            driver = await _db.Drivers.AsNoTracking().FirstOrDefaultAsync(d => d.Id == trip.DriverId);
        }

        return new TripResponse
        {
            Id = trip.Id,
            PassengerId = trip.PassengerId,
            DriverId = trip.DriverId,
            DriverName = driver?.FullName,
            VehiclePlate = driver?.VehiclePlate,
            PickupLocation = trip.PickupLocation,
            DropoffLocation = trip.DropoffLocation,
            Status = trip.Status.ToString(),
            CreatedAt = trip.CreatedAt,
            UpdatedAt = trip.UpdatedAt
        };
    }
}
