using Microsoft.EntityFrameworkCore;
using NextIT.Middleware.Core.Entities;

namespace NextIT.Middleware.Infrastructure.Persistence;

/// <summary>The middleware database (NextIT_Middleware).</summary>
public class MiddlewareDbContext(DbContextOptions<MiddlewareDbContext> options) : DbContext(options)
{
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<RawDeviceLog> RawDeviceLogs => Set<RawDeviceLog>();
    public DbSet<NormalizedEvent> NormalizedEvents => Set<NormalizedEvent>();
    public DbSet<DeviceSyncCheckpoint> DeviceSyncCheckpoints => Set<DeviceSyncCheckpoint>();
    public DbSet<DeviceCommand> DeviceCommands => Set<DeviceCommand>();
    public DbSet<OutboxEvent> OutboxEvents => Set<OutboxEvent>();
    public DbSet<DeadLetter> DeadLetters => Set<DeadLetter>();
    public DbSet<Alert> Alerts => Set<Alert>();
    public DbSet<AppUser> AppUsers => Set<AppUser>();
    public DbSet<AuditEntry> AuditLog => Set<AuditEntry>();
    public DbSet<AppSetting> AppSettings => Set<AppSetting>();
    public DbSet<ServiceHeartbeat> ServiceHeartbeats => Set<ServiceHeartbeat>();
    public DbSet<SysLog> SysLogs => Set<SysLog>();
    public DbSet<SysErrorLog> SysErrorLogs => Set<SysErrorLog>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema("mw");

        b.Entity<Device>(e =>
        {
            e.Property(x => x.SerialNumber).HasMaxLength(64).IsRequired();
            e.HasIndex(x => x.SerialNumber).IsUnique();
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Vendor).HasMaxLength(40);
            e.Property(x => x.Model).HasMaxLength(60);
            e.Property(x => x.Firmware).HasMaxLength(60);
            e.Property(x => x.IpAddress).HasMaxLength(45);
            e.Property(x => x.Location).HasMaxLength(120);
            e.Property(x => x.Protocol).HasMaxLength(10);
            e.Property(x => x.DeviceType).HasMaxLength(20);
            e.Property(x => x.TimeZone).HasMaxLength(64);
            e.Property(x => x.CommKeyProtected).HasMaxLength(512);
        });

        b.Entity<RawDeviceLog>(e =>
        {
            e.Property(x => x.Kind).HasMaxLength(30);
            e.HasIndex(x => new { x.ProcessedUtc, x.Id });
            e.HasIndex(x => new { x.DeviceId, x.ReceivedUtc });
            e.HasOne(x => x.Device).WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<NormalizedEvent>(e =>
        {
            e.Property(x => x.DeviceSerial).HasMaxLength(64);
            e.Property(x => x.UserId).HasMaxLength(32);
            e.Property(x => x.EventType).HasMaxLength(20);
            e.Property(x => x.PunchState).HasMaxLength(20);
            e.Property(x => x.VerifyMode).HasMaxLength(40);
            e.Property(x => x.DeviceLocalTime).HasColumnType("datetime2(0)");
            e.HasIndex(x => x.EventId).IsUnique();
            // De-duplication: one record per device serial + log number (+ log reset generation).
            e.HasIndex(x => new { x.DeviceSerial, x.LogEpoch, x.DeviceLogId }).IsUnique();
            e.HasIndex(x => new { x.UserId, x.EventUtc });
            e.HasOne(x => x.Device).WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<DeviceSyncCheckpoint>(e =>
        {
            e.Property(x => x.Kind).HasMaxLength(30);
            e.HasIndex(x => new { x.DeviceId, x.Kind }).IsUnique();
            e.HasOne(x => x.Device).WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<DeviceCommand>(e =>
        {
            e.Property(x => x.Command).HasMaxLength(2000);
            e.Property(x => x.CreatedBy).HasMaxLength(64);
            e.HasIndex(x => new { x.DeviceId, x.Status });
            e.HasOne(x => x.Device).WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<OutboxEvent>(e =>
        {
            e.Property(x => x.Type).HasMaxLength(60);
            e.HasIndex(x => x.EventId).IsUnique();
            e.HasIndex(x => new { x.DeliveredUtc, x.NextAttemptUtc });
        });

        b.Entity<DeadLetter>(e =>
        {
            e.Property(x => x.Type).HasMaxLength(60);
            e.HasIndex(x => x.EventId);
        });

        b.Entity<Alert>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(40);
            e.Property(x => x.Message).HasMaxLength(500);
            e.Property(x => x.AcknowledgedBy).HasMaxLength(64);
            e.HasIndex(x => new { x.AcknowledgedUtc, x.RaisedUtc });
            e.HasOne(x => x.Device).WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<AppUser>(e =>
        {
            e.Property(x => x.UserName).HasMaxLength(64).IsRequired();
            e.HasIndex(x => x.UserName).IsUnique();
            e.Property(x => x.DisplayName).HasMaxLength(100);
            e.Property(x => x.Role).HasMaxLength(20);
        });

        b.Entity<AuditEntry>(e =>
        {
            e.ToTable("AuditLog");
            e.Property(x => x.UserName).HasMaxLength(64);
            e.Property(x => x.Action).HasMaxLength(100);
            e.Property(x => x.Target).HasMaxLength(200);
            e.Property(x => x.IpAddress).HasMaxLength(45);
            e.HasIndex(x => x.AtUtc);
        });

        b.Entity<AppSetting>(e =>
        {
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(120);
            e.Property(x => x.UpdatedBy).HasMaxLength(64);
        });

        b.Entity<ServiceHeartbeat>(e =>
        {
            e.HasKey(x => x.ServiceKey);
            e.Property(x => x.ServiceKey).HasMaxLength(120);
            e.Property(x => x.ServiceName).HasMaxLength(40);
            e.Property(x => x.MachineName).HasMaxLength(80);
            e.Property(x => x.Version).HasMaxLength(40);
        });

        b.Entity<SysLog>(e =>
        {
            e.ToTable("sys_logs");
            e.Property(x => x.Level).HasMaxLength(12);
            e.Property(x => x.Service).HasMaxLength(40);
            e.Property(x => x.MachineName).HasMaxLength(80);
            e.Property(x => x.Source).HasMaxLength(256);
            e.Property(x => x.RequestPath).HasMaxLength(400);
            e.Property(x => x.UserName).HasMaxLength(64);
            e.HasIndex(x => x.TimestampUtc);
            e.HasIndex(x => new { x.Level, x.TimestampUtc });
        });

        b.Entity<SysErrorLog>(e =>
        {
            e.ToTable("sys_errorLogs");
            e.Property(x => x.Level).HasMaxLength(12);
            e.Property(x => x.Service).HasMaxLength(40);
            e.Property(x => x.MachineName).HasMaxLength(80);
            e.Property(x => x.Source).HasMaxLength(256);
            e.Property(x => x.ExceptionType).HasMaxLength(256);
            e.Property(x => x.ExceptionMessage).HasMaxLength(2000);
            e.Property(x => x.RequestPath).HasMaxLength(400);
            e.Property(x => x.UserName).HasMaxLength(64);
            e.Property(x => x.ResolvedBy).HasMaxLength(64);
            e.Property(x => x.ResolutionNote).HasMaxLength(1000);
            e.HasIndex(x => new { x.IsResolved, x.TimestampUtc });
            e.HasIndex(x => x.TimestampUtc);
        });
    }
}
