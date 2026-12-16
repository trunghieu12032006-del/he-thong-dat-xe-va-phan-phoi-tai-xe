using Microsoft.EntityFrameworkCore;
using Shared.Contracts.Entities;
using Shared.Contracts.Enums;

namespace MatchingWorker.Data;

public class MatchingDbContext : DbContext
{
    public MatchingDbContext(DbContextOptions<MatchingDbContext> options) : base(options)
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

    public static async Task EnsureInitializedAsync(MatchingDbContext db)
    {
        await db.Database.EnsureCreatedAsync();
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
        await db.Database.ExecuteSqlRawAsync("PRAGMA busy_timeout=5000;");
    }
}
