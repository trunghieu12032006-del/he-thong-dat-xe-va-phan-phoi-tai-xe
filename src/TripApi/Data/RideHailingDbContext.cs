using System.Data;
using Microsoft.EntityFrameworkCore;
using Shared.Contracts.Entities;
using Shared.Contracts.Enums;

namespace TripApi.Data;

public class RideHailingDbContext : DbContext
{
    public RideHailingDbContext(DbContextOptions<RideHailingDbContext> options) : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<Driver> Drivers => Set<Driver>();
    public DbSet<Trip> Trips => Set<Trip>();
    public DbSet<TripEvent> TripEvents => Set<TripEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(u => u.Id);
            entity.Property(u => u.Id).HasMaxLength(100);
            entity.Property(u => u.FullName).IsRequired().HasMaxLength(150);
            entity.Property(u => u.Phone).IsRequired().HasMaxLength(30);
            entity.Property(u => u.Email).IsRequired().HasMaxLength(150);
        });

        modelBuilder.Entity<Driver>(entity =>
        {
            entity.HasKey(d => d.Id);
            entity.Property(d => d.Id).HasMaxLength(50);
            entity.Property(d => d.FullName).IsRequired().HasMaxLength(150);
            entity.Property(d => d.Phone).IsRequired().HasMaxLength(30);
            entity.Property(d => d.VehiclePlate).IsRequired().HasMaxLength(30);
            entity.Property(d => d.VehicleType).IsRequired().HasMaxLength(50);
            entity.HasIndex(d => d.IsAvailable);
        });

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
            entity.HasIndex(t => t.DriverId);
            entity.HasIndex(t => t.Status);

            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(t => t.PassengerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne<Driver>()
                .WithMany()
                .HasForeignKey(t => t.DriverId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<TripEvent>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.OldStatus).IsRequired().HasMaxLength(30);
            entity.Property(e => e.NewStatus).IsRequired().HasMaxLength(30);
            entity.HasIndex(e => e.TripId);

            entity.HasOne<Trip>()
                .WithMany()
                .HasForeignKey(e => e.TripId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }

    public static async Task InitializeAsync(RideHailingDbContext db)
    {
        await db.Database.EnsureCreatedAsync();

        // Bật WAL mode cho SQLite để TripApi và MatchingWorker truy cập đồng thời an toàn
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
        await db.Database.ExecuteSqlRawAsync("PRAGMA busy_timeout=5000;");

        await EnsureSchemaUpgradedAsync(db);
        await SeedInitialDataAsync(db);
    }

    private static async Task EnsureSchemaUpgradedAsync(RideHailingDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "Users" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_Users" PRIMARY KEY,
                "FullName" TEXT NOT NULL,
                "Phone" TEXT NOT NULL,
                "Email" TEXT NOT NULL,
                "CreatedAt" TEXT NOT NULL
            );
            """);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "TripEvents" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_TripEvents" PRIMARY KEY,
                "TripId" TEXT NOT NULL,
                "OldStatus" TEXT NOT NULL,
                "NewStatus" TEXT NOT NULL,
                "CreatedAt" TEXT NOT NULL,
                CONSTRAINT "FK_TripEvents_Trips_TripId" FOREIGN KEY ("TripId") REFERENCES "Trips" ("Id") ON DELETE CASCADE
            );
            """);

        await db.Database.ExecuteSqlRawAsync(
            """CREATE INDEX IF NOT EXISTS "IX_TripEvents_TripId" ON "TripEvents" ("TripId");""");

        var driverColumns = await GetTableColumnsAsync(db, "Drivers");
        if (!driverColumns.Contains("Phone"))
        {
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "Drivers" ADD COLUMN "Phone" TEXT NOT NULL DEFAULT '';""");
        }
        if (!driverColumns.Contains("CreatedAt"))
        {
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "Drivers" ADD COLUMN "CreatedAt" TEXT NOT NULL DEFAULT '2026-01-01T00:00:00.0000000Z';""");
        }
        await db.Database.ExecuteSqlRawAsync(
            """UPDATE "Drivers" SET "CreatedAt" = '2026-01-01T00:00:00.0000000Z' WHERE "CreatedAt" = '' OR "CreatedAt" IS NULL;""");
    }

    private static async Task<HashSet<string>> GetTableColumnsAsync(DbContext db, string tableName)
    {
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var conn = db.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open)
        {
            await conn.OpenAsync();
        }

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"PRAGMA table_info('{tableName}');";
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            columns.Add(reader.GetString(1));
        }
        return columns;
    }

    private static async Task SeedInitialDataAsync(RideHailingDbContext db)
    {
        var now = DateTime.UtcNow;

        if (!await db.Users.AnyAsync())
        {
            await db.Users.AddRangeAsync(
                new User
                {
                    Id = "user-01",
                    FullName = "Nguyễn Minh Anh",
                    Phone = "0901234567",
                    Email = "minhanh@example.com",
                    CreatedAt = now.AddDays(-5)
                },
                new User
                {
                    Id = "user-02",
                    FullName = "Trần Hoàng Nam",
                    Phone = "0912345678",
                    Email = "hoangnam@example.com",
                    CreatedAt = now.AddDays(-3)
                },
                new User
                {
                    Id = "user-03",
                    FullName = "Lê Thu Hà",
                    Phone = "0987654321",
                    Email = "thuha@example.com",
                    CreatedAt = now.AddDays(-1)
                }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.Drivers.AnyAsync())
        {
            var baseTime = now.AddHours(-2);
            var seedDrivers = new List<Driver>
            {
                new()
                {
                    Id = "DR-001",
                    FullName = "Nguyễn Văn An",
                    Phone = "0909000111",
                    VehiclePlate = "29A-123.45",
                    VehicleType = "4 chỗ",
                    IsAvailable = true,
                    LastAssignedAt = baseTime.AddMinutes(-50),
                    CreatedAt = baseTime
                },
                new()
                {
                    Id = "DR-002",
                    FullName = "Trần Minh Bình",
                    Phone = "0909000222",
                    VehiclePlate = "29A-678.90",
                    VehicleType = "4 chỗ",
                    IsAvailable = true,
                    LastAssignedAt = baseTime.AddMinutes(-40),
                    CreatedAt = baseTime
                },
                new()
                {
                    Id = "DR-003",
                    FullName = "Lê Hoàng Cường",
                    Phone = "0909000333",
                    VehiclePlate = "29B-456.78",
                    VehicleType = "7 chỗ",
                    IsAvailable = true,
                    LastAssignedAt = baseTime.AddMinutes(-30),
                    CreatedAt = baseTime
                },
                new()
                {
                    Id = "DR-004",
                    FullName = "Phạm Quốc Dũng",
                    Phone = "0909000444",
                    VehiclePlate = "29D-222.33",
                    VehicleType = "Xe máy",
                    IsAvailable = true,
                    LastAssignedAt = baseTime.AddMinutes(-20),
                    CreatedAt = baseTime
                },
                new()
                {
                    Id = "DR-005",
                    FullName = "Hoàng Thị Mai",
                    Phone = "0909000555",
                    VehiclePlate = "29E-888.99",
                    VehicleType = "4 chỗ",
                    IsAvailable = true,
                    LastAssignedAt = baseTime.AddMinutes(-10),
                    CreatedAt = baseTime
                }
            };

            await db.Drivers.AddRangeAsync(seedDrivers);
            await db.SaveChangesAsync();
        }
        else
        {
            var defaultPhones = new Dictionary<string, string>
            {
                ["DR-001"] = "0909000111",
                ["DR-002"] = "0909000222",
                ["DR-003"] = "0909000333",
                ["DR-004"] = "0909000444",
                ["DR-005"] = "0909000555"
            };
            var existingDrivers = await db.Drivers.Where(d => d.Phone == "").ToListAsync();
            if (existingDrivers.Count > 0)
            {
                foreach (var drv in existingDrivers)
                {
                    if (defaultPhones.TryGetValue(drv.Id, out var phone))
                    {
                        drv.Phone = phone;
                    }
                    if (drv.CreatedAt == DateTime.MinValue)
                    {
                        drv.CreatedAt = now;
                    }
                }
                await db.SaveChangesAsync();
            }
        }
    }
}
