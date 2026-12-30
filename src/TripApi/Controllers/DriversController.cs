using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shared.Contracts.DTOs;
using Shared.Contracts.Entities;
using Shared.Contracts.Enums;
using TripApi.Data;

namespace TripApi.Controllers;

[ApiController]
[Route("drivers")]
public class DriversController : ControllerBase
{
    private readonly RideHailingDbContext _db;

    public DriversController(RideHailingDbContext db)
    {
        _db = db;
    }

    /// <summary>
    /// GET /drivers: Lấy danh sách toàn bộ tài xế (có thể lọc theo ?available=true|false).
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<DriverResponse>>> GetAllDrivers([FromQuery] bool? available)
    {
        var query = _db.Drivers.AsNoTracking();
        if (available.HasValue)
        {
            query = query.Where(d => d.IsAvailable == available.Value);
        }

        var drivers = await query
            .OrderBy(d => d.Id)
            .ToListAsync();

        var activeTrips = await _db.Trips
            .AsNoTracking()
            .Where(t => t.DriverId != null && (t.Status == TripStatus.Matched || t.Status == TripStatus.InProgress))
            .ToListAsync();

        var activeByDriver = activeTrips
            .GroupBy(t => t.DriverId!)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.CreatedAt).First());

        var result = drivers.Select(d =>
        {
            activeByDriver.TryGetValue(d.Id, out var activeTrip);
            return MapDriver(d, activeTrip);
        });

        return Ok(result);
    }

    /// <summary>
    /// GET /drivers/available: Lấy danh sách tài xế đang khả dụng.
    /// </summary>
    [HttpGet("available")]
    public async Task<ActionResult<IEnumerable<DriverResponse>>> GetAvailableDrivers()
    {
        var drivers = await _db.Drivers
            .AsNoTracking()
            .Where(d => d.IsAvailable)
            .OrderBy(d => d.LastAssignedAt)
            .Select(d => new DriverResponse
            {
                Id = d.Id,
                FullName = d.FullName,
                Phone = d.Phone,
                VehiclePlate = d.VehiclePlate,
                VehicleType = d.VehicleType,
                IsAvailable = d.IsAvailable,
                LastAssignedAt = d.LastAssignedAt,
                CreatedAt = d.CreatedAt
            })
            .ToListAsync();

        return Ok(drivers);
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<DriverResponse>> GetDriverById(string id)
    {
        var driver = await _db.Drivers.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id);
        if (driver is null)
        {
            return NotFound(new { message = $"Không tìm thấy tài xế với ID '{id}'." });
        }

        var activeTrip = await _db.Trips
            .AsNoTracking()
            .Where(t => t.DriverId == id && (t.Status == TripStatus.Matched || t.Status == TripStatus.InProgress))
            .OrderByDescending(t => t.CreatedAt)
            .FirstOrDefaultAsync();

        return Ok(MapDriver(driver, activeTrip));
    }

    [HttpPost]
    public async Task<ActionResult<DriverResponse>> CreateDriver([FromBody] CreateDriverRequest request)
    {
        var id = string.IsNullOrWhiteSpace(request.Id)
            ? $"DR-{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}"
            : request.Id.Trim();

        if (await _db.Drivers.AnyAsync(d => d.Id == id))
        {
            return Conflict(new { message = $"Tài xế với ID '{id}' đã tồn tại." });
        }

        var driver = new Driver
        {
            Id = id,
            FullName = request.FullName.Trim(),
            Phone = request.Phone.Trim(),
            VehiclePlate = request.VehiclePlate.Trim(),
            VehicleType = request.VehicleType.Trim(),
            IsAvailable = request.IsAvailable,
            LastAssignedAt = DateTime.UtcNow.AddHours(-1),
            CreatedAt = DateTime.UtcNow
        };

        _db.Drivers.Add(driver);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetDriverById), new { id = driver.Id }, MapDriver(driver, null));
    }

    [HttpPut("{id}")]
    public async Task<ActionResult<DriverResponse>> UpdateDriver(string id, [FromBody] UpdateDriverRequest request)
    {
        var driver = await _db.Drivers.FirstOrDefaultAsync(d => d.Id == id);
        if (driver is null)
        {
            return NotFound(new { message = $"Không tìm thấy tài xế với ID '{id}'." });
        }

        var activeTrip = await _db.Trips
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.DriverId == id && (t.Status == TripStatus.Matched || t.Status == TripStatus.InProgress));

        if (request.IsAvailable && activeTrip is not null)
        {
            return BadRequest(new
            {
                message = $"Không thể đặt tài xế '{id}' thành khả dụng khi đang thực hiện chuyến xe {activeTrip.Id}."
            });
        }

        driver.FullName = request.FullName.Trim();
        driver.Phone = request.Phone.Trim();
        driver.VehiclePlate = request.VehiclePlate.Trim();
        driver.VehicleType = request.VehicleType.Trim();
        driver.IsAvailable = request.IsAvailable;

        await _db.SaveChangesAsync();

        return Ok(MapDriver(driver, activeTrip));
    }

    [HttpPatch("{id}/availability")]
    public async Task<ActionResult<DriverResponse>> UpdateAvailability(
        string id,
        [FromBody] UpdateDriverAvailabilityRequest request)
    {
        var driver = await _db.Drivers.FirstOrDefaultAsync(d => d.Id == id);
        if (driver is null)
        {
            return NotFound(new { message = $"Không tìm thấy tài xế với ID '{id}'." });
        }

        var activeTrip = await _db.Trips
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.DriverId == id && (t.Status == TripStatus.Matched || t.Status == TripStatus.InProgress));

        if (request.IsAvailable && activeTrip is not null)
        {
            return BadRequest(new
            {
                message = $"Tài xế '{id}' đang thực hiện chuyến xe {activeTrip.Id}, chưa thể chuyển sang khả dụng."
            });
        }

        driver.IsAvailable = request.IsAvailable;
        await _db.SaveChangesAsync();

        return Ok(MapDriver(driver, activeTrip));
    }

    private static DriverResponse MapDriver(Driver d, Trip? activeTrip) => new()
    {
        Id = d.Id,
        FullName = d.FullName,
        Phone = d.Phone,
        VehiclePlate = d.VehiclePlate,
        VehicleType = d.VehicleType,
        IsAvailable = d.IsAvailable,
        LastAssignedAt = d.LastAssignedAt,
        CreatedAt = d.CreatedAt,
        ActiveTripId = activeTrip?.Id,
        ActiveTripStatus = activeTrip?.Status.ToString()
    };
}
