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
    /// GET /trips: Lấy danh sách toàn bộ chuyến xe (hỗ trợ lọc ?status=...&passengerId=...).
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<TripResponse>>> GetAllTrips(
        [FromQuery] string? status,
        [FromQuery] string? passengerId)
    {
        var query = _db.Trips.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<TripStatus>(status.Trim(), ignoreCase: true, out var parsedStatus))
            {
                return BadRequest(new { message = $"Trạng thái lọc '{status}' không hợp lệ." });
            }
            query = query.Where(t => t.Status == parsedStatus);
        }

        if (!string.IsNullOrWhiteSpace(passengerId))
        {
            var pid = passengerId.Trim();
            query = query.Where(t => t.PassengerId == pid);
        }

        var trips = await query
            .OrderByDescending(t => t.CreatedAt)
            .ToListAsync();

        return Ok(await BuildTripResponsesAsync(trips));
    }

    /// <summary>
    /// POST /trips: Tạo yêu cầu chuyến xe mới và đẩy yêu cầu ghép tài xế vào RabbitMQ.
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<TripResponse>> CreateTrip([FromBody] CreateTripRequest request)
    {
        var passengerId = request.PassengerId.Trim();
        var pickupLocation = request.PickupLocation.Trim();
        var dropoffLocation = request.ResolveDropoffLocation();

        if (string.IsNullOrWhiteSpace(dropoffLocation))
        {
            return BadRequest(new { message = "dropoffLocation (hoặc destination) là bắt buộc." });
        }

        await using var transaction = await _db.Database.BeginTransactionAsync();

        // Đảm bảo hành khách tồn tại trong bảng Users để giữ toàn vẹn khóa ngoại
        var passenger = await _db.Users.FirstOrDefaultAsync(u => u.Id == passengerId);
        if (passenger is null)
        {
            passenger = new User
            {
                Id = passengerId,
                FullName = passengerId,
                Phone = string.Empty,
                Email = string.Empty,
                CreatedAt = DateTime.UtcNow
            };
            _db.Users.Add(passenger);
        }

        var now = DateTime.UtcNow;
        var trip = new Trip
        {
            Id = Guid.NewGuid(),
            PassengerId = passengerId,
            PickupLocation = pickupLocation,
            DropoffLocation = dropoffLocation,
            Status = TripStatus.Requested,
            CreatedAt = now
        };

        _db.Trips.Add(trip);
        _db.TripEvents.Add(new TripEvent
        {
            Id = Guid.NewGuid(),
            TripId = trip.Id,
            OldStatus = "None",
            NewStatus = TripStatus.Requested.ToString(),
            CreatedAt = now
        });

        await _db.SaveChangesAsync();

        try
        {
            var matchEvent = new TripMatchRequestedEvent
            {
                TripId = trip.Id,
                PassengerId = trip.PassengerId,
                PickupLocation = trip.PickupLocation,
                DropoffLocation = trip.DropoffLocation,
                CreatedAt = trip.CreatedAt
            };
            _publisher.PublishTripMatchRequested(matchEvent);

            var createdStatusEvent = new TripStatusChangedEvent
            {
                TripId = trip.Id,
                PassengerId = trip.PassengerId,
                OldStatus = "None",
                NewStatus = TripStatus.Requested.ToString(),
                UpdatedAt = now,
                Message = $"Đã tạo yêu cầu chuyến xe {trip.Id} từ {trip.PickupLocation} đến {trip.DropoffLocation}. Đang tìm tài xế..."
            };
            _publisher.PublishTripStatusChanged(createdStatusEvent);

            await transaction.CommitAsync();
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            _logger.LogError(ex, "Không thể đẩy yêu cầu chuyến {TripId} lên RabbitMQ.", trip.Id);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                message = "Hệ thống hàng đợi RabbitMQ hiện không khả dụng, chưa thể tạo chuyến xe."
            });
        }

        _logger.LogInformation("Tạo chuyến xe {TripId} cho hành khách {PassengerId}", trip.Id, trip.PassengerId);

        var response = await BuildTripResponseAsync(trip, includeEvents: true);
        return CreatedAtAction(nameof(GetTripById), new { id = trip.Id }, response);
    }

    /// <summary>
    /// GET /trips/{id}: Xem chi tiết chuyến xe (bao gồm hành khách, tài xế, trạng thái và lịch sử sự kiện).
    /// </summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<TripResponse>> GetTripById(Guid id)
    {
        var trip = await _db.Trips.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
        if (trip is null)
        {
            return NotFound(new { message = $"Không tìm thấy chuyến xe với ID {id}." });
        }

        return Ok(await BuildTripResponseAsync(trip, includeEvents: true));
    }

    /// <summary>
    /// GET /trips/{id}/events: Lấy lịch sử chuyển trạng thái của chuyến xe.
    /// </summary>
    [HttpGet("{id:guid}/events")]
    public async Task<ActionResult<IEnumerable<TripEventResponse>>> GetTripEvents(Guid id)
    {
        if (!await _db.Trips.AsNoTracking().AnyAsync(t => t.Id == id))
        {
            return NotFound(new { message = $"Không tìm thấy chuyến xe với ID {id}." });
        }

        var events = await _db.TripEvents
            .AsNoTracking()
            .Where(e => e.TripId == id)
            .OrderBy(e => e.CreatedAt)
            .Select(e => new TripEventResponse
            {
                Id = e.Id,
                TripId = e.TripId,
                OldStatus = e.OldStatus,
                NewStatus = e.NewStatus,
                CreatedAt = e.CreatedAt
            })
            .ToListAsync();

        return Ok(events);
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

        return Ok(await BuildTripResponsesAsync(trips));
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

        await using var transaction = await _db.Database.BeginTransactionAsync();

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

        var now = DateTime.UtcNow;
        trip.Status = nextStatus;
        trip.UpdatedAt = now;

        _db.TripEvents.Add(new TripEvent
        {
            Id = Guid.NewGuid(),
            TripId = trip.Id,
            OldStatus = oldStatus.ToString(),
            NewStatus = nextStatus.ToString(),
            CreatedAt = now
        });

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
        await transaction.CommitAsync();

        var statusEvent = new TripStatusChangedEvent
        {
            TripId = trip.Id,
            PassengerId = trip.PassengerId,
            DriverId = trip.DriverId,
            DriverName = assignedDriver?.FullName,
            VehiclePlate = assignedDriver?.VehiclePlate,
            OldStatus = oldStatus.ToString(),
            NewStatus = nextStatus.ToString(),
            UpdatedAt = now,
            Message = $"Chuyến xe {trip.Id} đã chuyển trạng thái từ {oldStatus} sang {nextStatus}."
        };

        try
        {
            _publisher.PublishTripStatusChanged(statusEvent);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Đã cập nhật trạng thái chuyến {TripId} nhưng không thể gửi thông báo RabbitMQ.", trip.Id);
        }

        return Ok(await BuildTripResponseAsync(trip, includeEvents: true));
    }

    private async Task<List<TripResponse>> BuildTripResponsesAsync(List<Trip> trips)
    {
        if (trips.Count == 0)
        {
            return new List<TripResponse>();
        }

        var passengerIds = trips.Select(t => t.PassengerId).Distinct().ToList();
        var driverIds = trips
            .Where(t => !string.IsNullOrEmpty(t.DriverId))
            .Select(t => t.DriverId!)
            .Distinct()
            .ToList();

        var users = await _db.Users
            .AsNoTracking()
            .Where(u => passengerIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id);

        var drivers = await _db.Drivers
            .AsNoTracking()
            .Where(d => driverIds.Contains(d.Id))
            .ToDictionaryAsync(d => d.Id);

        return trips.Select(t =>
        {
            users.TryGetValue(t.PassengerId, out var user);
            drivers.TryGetValue(t.DriverId ?? string.Empty, out var drv);
            return new TripResponse
            {
                Id = t.Id,
                PassengerId = t.PassengerId,
                PassengerName = user?.FullName,
                PassengerPhone = user?.Phone,
                DriverId = t.DriverId,
                DriverName = drv?.FullName,
                DriverPhone = drv?.Phone,
                VehiclePlate = drv?.VehiclePlate,
                PickupLocation = t.PickupLocation,
                DropoffLocation = t.DropoffLocation,
                Status = t.Status.ToString(),
                CreatedAt = t.CreatedAt,
                UpdatedAt = t.UpdatedAt
            };
        }).ToList();
    }

    private async Task<TripResponse> BuildTripResponseAsync(Trip trip, bool includeEvents = false)
    {
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == trip.PassengerId);
        Driver? driver = null;
        if (!string.IsNullOrEmpty(trip.DriverId))
        {
            driver = await _db.Drivers.AsNoTracking().FirstOrDefaultAsync(d => d.Id == trip.DriverId);
        }

        List<TripEventResponse>? events = null;
        if (includeEvents)
        {
            events = await _db.TripEvents
                .AsNoTracking()
                .Where(e => e.TripId == trip.Id)
                .OrderBy(e => e.CreatedAt)
                .Select(e => new TripEventResponse
                {
                    Id = e.Id,
                    TripId = e.TripId,
                    OldStatus = e.OldStatus,
                    NewStatus = e.NewStatus,
                    CreatedAt = e.CreatedAt
                })
                .ToListAsync();
        }

        return new TripResponse
        {
            Id = trip.Id,
            PassengerId = trip.PassengerId,
            PassengerName = user?.FullName,
            PassengerPhone = user?.Phone,
            DriverId = trip.DriverId,
            DriverName = driver?.FullName,
            DriverPhone = driver?.Phone,
            VehiclePlate = driver?.VehiclePlate,
            PickupLocation = trip.PickupLocation,
            DropoffLocation = trip.DropoffLocation,
            Status = trip.Status.ToString(),
            CreatedAt = trip.CreatedAt,
            UpdatedAt = trip.UpdatedAt,
            Events = events
        };
    }
}
