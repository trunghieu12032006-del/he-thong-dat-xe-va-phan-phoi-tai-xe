using Microsoft.EntityFrameworkCore;
using Shared.Contracts.Entities;
using Shared.Contracts.Enums;

namespace TripApi.Data;

public class RideHailingDbContext : DbContext
{
    public RideHailingDbContext(DbContextOptions<RideHailingDbContext> options) : base(options)
    {
    }

    public DbSet<Trip> Trips => Set<Trip>();
    public DbSet<Driver> Drivers => Set<Driver>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Trip>(entity =>
        {
            entity.HasKey(t => t.Id);
            entity.Property(t => t.PassengerId).IsRequired().HasMaxLength(100);
            entity.Property(t => t.DriverId).HasMaxLength(50);
            entity.Property(t => t.PickupLocation).IsRequired().HasMaxLength(250);
            entity.Property(t => t.DropoffLocation).IsRequired().HasMaxLength(250);
            entity.Property(t => t.Status)
                .HasConversion(
                    v => v.ToString(),
                    v => Enum.Parse<TripStatus>(v))
                .IsRequired()
                .HasMaxLength(30);

            entity.HasIndex(t => t.PassengerId);
            entity.HasIndex(t => t.Status);
        });

        modelBuilder.Entity<Driver>(entity =>
        {
            entity.HasKey(d => d.Id);
            entity.Property(d => d.Id).HasMaxLength(50);
            entity.Property(d => d.FullName).IsRequired().HasMaxLength(150);
            entity.Property(d => d.VehiclePlate).IsRequired().HasMaxLength(30);
            entity.Property(d => d.VehicleType).IsRequired().HasMaxLength(50);
            entity.HasIndex(d => d.IsAvailable);
        });
    }

    public static async Task InitializeAsync(RideHailingDbContext db)
    {
        await db.Database.EnsureCreatedAsync();

        // Bật WAL mode cho SQLite để TripApi và MatchingWorker truy cập đồng thời an toàn
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
        await db.Database.ExecuteSqlRawAsync("PRAGMA busy_timeout=5000;");

        if (!await db.Drivers.AnyAsync())
        {
            var baseTime = DateTime.UtcNow.AddHours(-2);
            var seedDrivers = new List<Driver>
            {
                new()
                {
                    Id = "DR-001",
                    FullName = "Nguyễn Văn An",
                    VehiclePlate = "29A-123.45",
                    VehicleType = "4 chỗ",
                    IsAvailable = true,
                    LastAssignedAt = baseTime.AddMinutes(-50)
                },
                new()
                {
                    Id = "DR-002",
                    FullName = "Trần Minh Bình",
                    VehiclePlate = "29A-678.90",
                    VehicleType = "4 chỗ",
                    IsAvailable = true,
                    LastAssignedAt = baseTime.AddMinutes(-40)
                },
                new()
                {
                    Id = "DR-003",
                    FullName = "Lê Hoàng Cường",
                    VehiclePlate = "29B-456.78",
                    VehicleType = "7 chỗ",
                    IsAvailable = true,
                    LastAssignedAt = baseTime.AddMinutes(-30)
                },
                new()
                {
                    Id = "DR-004",
                    FullName = "Phạm Quốc Dũng",
                    VehiclePlate = "29D-222.33",
                    VehicleType = "Xe máy",
                    IsAvailable = true,
                    LastAssignedAt = baseTime.AddMinutes(-20)
                },
                new()
                {
                    Id = "DR-005",
                    FullName = "Hoàng Thị Mai",
                    VehiclePlate = "29E-888.99",
                    VehicleType = "4 chỗ",
                    IsAvailable = true,
                    LastAssignedAt = baseTime.AddMinutes(-10)
                }
            };

            await db.Drivers.AddRangeAsync(seedDrivers);
            await db.SaveChangesAsync();
        }
    }
}
