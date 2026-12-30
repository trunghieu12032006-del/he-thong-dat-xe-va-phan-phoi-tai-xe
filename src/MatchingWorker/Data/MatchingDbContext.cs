using System.Data;
using Microsoft.EntityFrameworkCore;
using Shared.Contracts.Entities;
using Shared.Contracts.Enums;

namespace MatchingWorker.Data;

public class MatchingDbContext : DbContext
{
    public MatchingDbContext(DbContextOptions<MatchingDbContext> options) : base(options)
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
        });

        modelBuilder.Entity<TripEvent>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.OldStatus).IsRequired().HasMaxLength(30);
            entity.Property(e => e.NewStatus).IsRequired().HasMaxLength(30);
            entity.HasIndex(e => e.TripId);
        });
    }

    public static async Task EnsureInitializedAsync(MatchingDbContext db)
    {
        await db.Database.EnsureCreatedAsync();
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
        await db.Database.ExecuteSqlRawAsync("PRAGMA busy_timeout=5000;");

        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "TripEvents" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_TripEvents" PRIMARY KEY,
                "TripId" TEXT NOT NULL,
                "OldStatus" TEXT NOT NULL,
                "NewStatus" TEXT NOT NULL,
                "CreatedAt" TEXT NOT NULL
            );
            """);

        var conn = db.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open)
        {
            await conn.OpenAsync();
        }
        var cols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "PRAGMA table_info('Drivers');";
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                cols.Add(reader.GetString(1));
            }
        }
        if (!cols.Contains("Phone"))
        {
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "Drivers" ADD COLUMN "Phone" TEXT NOT NULL DEFAULT '';""");
        }
        if (!cols.Contains("CreatedAt"))
        {
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "Drivers" ADD COLUMN "CreatedAt" TEXT NOT NULL DEFAULT '2026-01-01T00:00:00.0000000Z';""");
        }
        await db.Database.ExecuteSqlRawAsync(
            """UPDATE "Drivers" SET "CreatedAt" = '2026-01-01T00:00:00.0000000Z' WHERE "CreatedAt" = '' OR "CreatedAt" IS NULL;""");
    }
}
