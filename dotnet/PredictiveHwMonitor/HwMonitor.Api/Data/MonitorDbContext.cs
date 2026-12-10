using Microsoft.EntityFrameworkCore;

namespace HwMonitor.Api.Data;

public class MonitorDbContext(DbContextOptions<MonitorDbContext> options) : DbContext(options)
{
    public DbSet<Machine> Machines => Set<Machine>();
    public DbSet<TelemetryRecord> TelemetryRecords => Set<TelemetryRecord>();
    public DbSet<HealthAlert> HealthAlerts => Set<HealthAlert>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Machine>(entity =>
        {
            entity.Property(m => m.MachineName).HasMaxLength(128).IsRequired();
            entity.HasIndex(m => m.MachineName).IsUnique();
        });

        modelBuilder.Entity<TelemetryRecord>(entity =>
        {
            entity.HasIndex(t => new { t.MachineId, t.TimestampUtc });
            entity.HasOne(t => t.Machine)
                  .WithMany(m => m.TelemetryRecords)
                  .HasForeignKey(t => t.MachineId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<HealthAlert>(entity =>
        {
            entity.Property(a => a.Severity).HasMaxLength(32).IsRequired();
            entity.Property(a => a.Metric).HasMaxLength(64).IsRequired();
            entity.Property(a => a.Message).HasMaxLength(512).IsRequired();
            entity.HasIndex(a => new { a.MachineId, a.TimestampUtc });
        });
    }
}