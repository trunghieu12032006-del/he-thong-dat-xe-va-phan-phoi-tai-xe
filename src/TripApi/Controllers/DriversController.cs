using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shared.Contracts.DTOs;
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
                VehiclePlate = d.VehiclePlate,
                VehicleType = d.VehicleType,
                IsAvailable = d.IsAvailable,
                LastAssignedAt = d.LastAssignedAt
            })
            .ToListAsync();

        return Ok(drivers);
    }
}
