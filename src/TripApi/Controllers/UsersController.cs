using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shared.Contracts.DTOs;
using Shared.Contracts.Entities;
using TripApi.Data;

namespace TripApi.Controllers;

[ApiController]
[Route("users")]
public class UsersController : ControllerBase
{
    private readonly RideHailingDbContext _db;

    public UsersController(RideHailingDbContext db)
    {
        _db = db;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<UserResponse>>> GetAllUsers()
    {
        var tripCounts = await _db.Trips
            .AsNoTracking()
            .GroupBy(t => t.PassengerId)
            .Select(g => new { PassengerId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.PassengerId, x => x.Count);

        var users = await _db.Users
            .AsNoTracking()
            .OrderByDescending(u => u.CreatedAt)
            .ToListAsync();

        var result = users.Select(u => new UserResponse
        {
            Id = u.Id,
            FullName = u.FullName,
            Phone = u.Phone,
            Email = u.Email,
            CreatedAt = u.CreatedAt,
            TotalTrips = tripCounts.GetValueOrDefault(u.Id, 0)
        });

        return Ok(result);
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<UserResponse>> GetUserById(string id)
    {
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
        if (user is null)
        {
            return NotFound(new { message = $"Không tìm thấy hành khách với ID '{id}'." });
        }

        var totalTrips = await _db.Trips.AsNoTracking().CountAsync(t => t.PassengerId == id);
        return Ok(new UserResponse
        {
            Id = user.Id,
            FullName = user.FullName,
            Phone = user.Phone,
            Email = user.Email,
            CreatedAt = user.CreatedAt,
            TotalTrips = totalTrips
        });
    }

    [HttpPost]
    public async Task<ActionResult<UserResponse>> CreateUser([FromBody] CreateUserRequest request)
    {
        var id = string.IsNullOrWhiteSpace(request.Id)
            ? $"user-{Guid.NewGuid().ToString("N")[..6]}"
            : request.Id.Trim();

        if (await _db.Users.AnyAsync(u => u.Id == id))
        {
            return Conflict(new { message = $"Hành khách với ID '{id}' đã tồn tại." });
        }

        var user = new User
        {
            Id = id,
            FullName = request.FullName.Trim(),
            Phone = request.Phone.Trim(),
            Email = request.Email.Trim(),
            CreatedAt = DateTime.UtcNow
        };

        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        var response = new UserResponse
        {
            Id = user.Id,
            FullName = user.FullName,
            Phone = user.Phone,
            Email = user.Email,
            CreatedAt = user.CreatedAt,
            TotalTrips = 0
        };

        return CreatedAtAction(nameof(GetUserById), new { id = user.Id }, response);
    }

    [HttpPut("{id}")]
    public async Task<ActionResult<UserResponse>> UpdateUser(string id, [FromBody] UpdateUserRequest request)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id);
        if (user is null)
        {
            return NotFound(new { message = $"Không tìm thấy hành khách với ID '{id}'." });
        }

        user.FullName = request.FullName.Trim();
        user.Phone = request.Phone.Trim();
        user.Email = request.Email.Trim();

        await _db.SaveChangesAsync();

        var totalTrips = await _db.Trips.AsNoTracking().CountAsync(t => t.PassengerId == id);
        return Ok(new UserResponse
        {
            Id = user.Id,
            FullName = user.FullName,
            Phone = user.Phone,
            Email = user.Email,
            CreatedAt = user.CreatedAt,
            TotalTrips = totalTrips
        });
    }
}
