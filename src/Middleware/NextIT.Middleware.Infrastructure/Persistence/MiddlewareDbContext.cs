using Microsoft.EntityFrameworkCore;
using NextIT.Middleware.Core.Entities;

namespace NextIT.Middleware.Infrastructure.Persistence;

/// <summary>
/// The NextIT Bridge database (NextIT_Middleware), schema "mw".
/// Tables are named PREFIX_Name by module: DEV_ devices, EVT_ device events, CMD_ commands,
/// NTF_ notifications, SYS_ system. Simulator tables (SIM_) follow in v0.4.0.
/// </summary>
public class MiddlewareDbContext(DbContextOptions<MiddlewareDbContext> options) : DbContext(options)
{
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<RawDeviceLog> RawDeviceLogs => Set<RawDeviceLog>();
    public DbSet<NormalizedEvent> NormalizedEvents => Set<NormalizedEvent>();
    public DbSet<DeviceSyncCheckpoint> DeviceSyncCheckpoints => Set<DeviceSyncCheckpoint>();
    public DbSet<DeviceCommand> DeviceCommands => Set<DeviceCommand>();
    public DbSet<OutboxEvent> OutboxEvents => Set<OutboxEvent>();
    public DbSet<DeadLetter> DeadLetters => Set<DeadLetter>();
    public DbSet<DeviceStatusChange> DeviceStatusChanges => Set<DeviceStatusChange>();
    public DbSet<DevicePunch> DevicePunches => Set<DevicePunch>();
    public DbSet<DevicePhoto> DevicePhotos => Set<DevicePhoto>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<NotificationRead> NotificationReads => Set<NotificationRead>();
    public DbSet<BridgeUser> Users => Set<BridgeUser>();
    public DbSet<UserCredential> UserCredentials => Set<UserCredential>();
    public DbSet<EnrollmentRequest> EnrollmentRequests => Set<EnrollmentRequest>();
    public DbSet<UserDeviceSync> UserDeviceSyncs => Set<UserDeviceSync>();
    public DbSet<AccessTimeZone> AccessTimeZones => Set<AccessTimeZone>();
    public DbSet<AccessHoliday> AccessHolidays => Set<AccessHoliday>();
    public DbSet<AccessDoor> AccessDoors => Set<AccessDoor>();
    public DbSet<AccessGroup> AccessGroups => Set<AccessGroup>();
    public DbSet<AccessGroupDoor> AccessGroupDoors => Set<AccessGroupDoor>();
    public DbSet<AccessGroupUser> AccessGroupUsers => Set<AccessGroupUser>();
    public DbSet<AccessRuleSync> AccessRuleSyncs => Set<AccessRuleSync>();
    public DbSet<AccessEvent> AccessEvents => Set<AccessEvent>();
    public DbSet<SimDevice> SimDevices => Set<SimDevice>();
    public DbSet<SimPerson> SimPeople => Set<SimPerson>();
    public DbSet<SimLogRecord> SimLogs => Set<SimLogRecord>();
    public DbSet<SimSetting> SimSettings => Set<SimSetting>();
    public DbSet<AppUser> AppUsers => Set<AppUser>();
    public DbSet<AuditEntry> AuditLog => Set<AuditEntry>();
    public DbSet<AppSetting> AppSettings => Set<AppSetting>();
    public DbSet<UiText> UiTexts => Set<UiText>();
    public DbSet<ServiceHeartbeat> ServiceHeartbeats => Set<ServiceHeartbeat>();
    public DbSet<SysLog> SysLogs => Set<SysLog>();
    public DbSet<SysErrorLog> SysErrorLogs => Set<SysErrorLog>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema("mw");

        // ---------- DEV_ devices ----------
        b.Entity<Device>(e =>
        {
            e.ToTable("DEV_Devices");
            e.Property(x => x.PushVersion).HasMaxLength(20);
            e.Property(x => x.LastAddress).HasMaxLength(64);
            e.Property(x => x.Direction).HasMaxLength(10);
            e.Property(x => x.ApprovedBy).HasMaxLength(64);
            e.HasIndex(x => x.Status);
            e.Property(x => x.SerialNumber).HasMaxLength(64).IsRequired();
            e.HasIndex(x => x.SerialNumber).IsUnique();
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.NameAr).HasMaxLength(100);
            e.Property(x => x.Vendor).HasMaxLength(40);
            e.Property(x => x.Model).HasMaxLength(60);
            e.Property(x => x.Firmware).HasMaxLength(60);
            e.Property(x => x.IpAddress).HasMaxLength(45);
            e.Property(x => x.Location).HasMaxLength(120);
            e.Property(x => x.LocationAr).HasMaxLength(120);
            e.Property(x => x.Protocol).HasMaxLength(10);
            e.Property(x => x.DeviceType).HasMaxLength(20);
            e.Property(x => x.TimeZone).HasMaxLength(64);
            e.Property(x => x.CommKeyProtected).HasMaxLength(512);
        });

        b.Entity<DeviceStatusChange>(e =>
        {
            e.ToTable("DEV_StatusHistory");
            e.HasIndex(x => new { x.DeviceId, x.ChangedUtc });
            e.HasOne(x => x.Device).WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Cascade);
        });

        // ---------- EVT_ device events ----------
        b.Entity<RawDeviceLog>(e =>
        {
            e.ToTable("EVT_RawLogs");
            e.Property(x => x.Kind).HasMaxLength(30);
            e.HasIndex(x => new { x.ProcessedUtc, x.Id });
            e.HasIndex(x => new { x.DeviceId, x.ReceivedUtc });
            e.HasOne(x => x.Device).WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<DevicePunch>(e =>
        {
            e.ToTable("EVT_Punches");
            e.Property(x => x.UserPin).HasMaxLength(32);
            e.Property(x => x.WorkCode).HasMaxLength(32);
            e.Property(x => x.PunchTimeLocal).HasColumnType("datetime2(0)");
            e.Property(x => x.PunchUtc).HasColumnType("datetime2(0)");
            // A device that resends the same line (lost "OK") does not create a second row.
            e.HasIndex(x => new { x.DeviceId, x.UserPin, x.PunchTimeLocal, x.PunchState, x.VerifyMode }).IsUnique();
            e.HasIndex(x => x.PunchUtc);
            e.HasIndex(x => new { x.UserPin, x.PunchUtc });
            e.HasOne(x => x.Device).WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<DevicePhoto>(e =>
        {
            e.ToTable("EVT_Photos");
            e.Property(x => x.FileName).HasMaxLength(200);
            e.Property(x => x.RelativePath).HasMaxLength(400);
            e.Property(x => x.UserPin).HasMaxLength(32);
            e.Property(x => x.TakenLocal).HasColumnType("datetime2(0)");
            e.HasIndex(x => new { x.DeviceId, x.UserPin, x.TakenLocal });
            e.HasOne(x => x.Device).WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<NormalizedEvent>(e =>
        {
            e.ToTable("EVT_AttendanceEvents");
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
            e.ToTable("EVT_SyncCheckpoints");
            e.Property(x => x.Stamp).HasMaxLength(40);
            e.Property(x => x.Kind).HasMaxLength(30);
            e.HasIndex(x => new { x.DeviceId, x.Kind }).IsUnique();
            e.HasOne(x => x.Device).WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Cascade);
        });

        // ---------- CMD_ commands ----------
        b.Entity<DeviceCommand>(e =>
        {
            e.ToTable("CMD_Commands");
            // No length limit: template commands carry fingerprint and face templates.
            e.Property(x => x.Command);
            e.Property(x => x.CreatedBy).HasMaxLength(64);
            e.HasIndex(x => new { x.DeviceId, x.Status });
            e.HasOne(x => x.Device).WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Cascade);
        });

        // ---------- NTF_ notifications ----------
        b.Entity<Notification>(e =>
        {
            e.ToTable("NTF_Notifications");
            e.Property(x => x.Type).HasMaxLength(40);
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Message).HasMaxLength(1000);
            e.Property(x => x.Link).HasMaxLength(300);
            e.Property(x => x.Key).HasMaxLength(120);
            e.HasIndex(x => x.CreatedUtc);
            e.HasIndex(x => new { x.Key, x.ResolvedUtc });
        });

        b.Entity<NotificationRead>(e =>
        {
            e.ToTable("NTF_Reads");
            e.HasKey(x => new { x.NotificationId, x.UserName });
            e.Property(x => x.UserName).HasMaxLength(64);
            e.HasOne<Notification>().WithMany().HasForeignKey(x => x.NotificationId).OnDelete(DeleteBehavior.Cascade);
        });

        // ---------- USR_ users ----------
        b.Entity<BridgeUser>(e =>
        {
            e.ToTable("USR_Users");
            e.Property(x => x.EmployeeNo).HasMaxLength(24);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.NameAr).HasMaxLength(100);
            e.Property(x => x.Department).HasMaxLength(100);
            e.Property(x => x.DepartmentAr).HasMaxLength(100);
            e.Property(x => x.CardNo).HasMaxLength(32);
            e.Property(x => x.Privilege).HasMaxLength(10);
            e.Property(x => x.CreatedBy).HasMaxLength(64);
            e.HasIndex(x => x.EmployeeNo).IsUnique();
            e.HasIndex(x => x.Name);
        });

        b.Entity<UserCredential>(e =>
        {
            e.ToTable("USR_Credentials");
            e.Property(x => x.Type).HasMaxLength(10);
            e.Property(x => x.Format).HasMaxLength(20);
            e.HasIndex(x => new { x.UserId, x.Type, x.Index }).IsUnique();
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<EnrollmentRequest>(e =>
        {
            e.ToTable("USR_EnrollmentRequests");
            e.Property(x => x.Pin).HasMaxLength(24);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.CardNo).HasMaxLength(32);
            e.Property(x => x.Privilege).HasMaxLength(10);
            e.Property(x => x.ReviewedBy).HasMaxLength(64);
            e.HasIndex(x => new { x.Status, x.CreatedUtc });
            e.HasIndex(x => new { x.DeviceId, x.Pin, x.Status });
            e.HasOne(x => x.Device).WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<UserDeviceSync>(e =>
        {
            e.ToTable("USR_DeviceSync");
            e.Property(x => x.LastError).HasMaxLength(500);
            e.HasIndex(x => new { x.UserId, x.DeviceId }).IsUnique();
            e.HasIndex(x => x.LastCommandId);
            e.HasOne<BridgeUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Device>().WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Cascade);
        });

        // ---------- ACC_ access control ----------
        b.Entity<AccessTimeZone>(e =>
        {
            e.ToTable("ACC_TimeZones");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.NameAr).HasMaxLength(100);
            e.Property(x => x.Days).HasMaxLength(200);
        });

        b.Entity<AccessHoliday>(e =>
        {
            e.ToTable("ACC_Holidays");
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.NameAr).HasMaxLength(100);
            e.HasIndex(x => x.Date).IsUnique();
        });

        b.Entity<AccessDoor>(e =>
        {
            e.ToTable("ACC_Doors");
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.NameAr).HasMaxLength(120);
            e.HasIndex(x => new { x.DeviceId, x.Number }).IsUnique();
            e.HasOne(x => x.Device).WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AccessGroup>(e =>
        {
            e.ToTable("ACC_Groups");
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.NameAr).HasMaxLength(100);
            e.HasOne(x => x.TimeZone).WithMany().HasForeignKey(x => x.TimeZoneId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Doors).WithOne().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Users).WithOne().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AccessGroupDoor>(e =>
        {
            e.ToTable("ACC_GroupDoors");
            e.HasKey(x => new { x.GroupId, x.DoorId });
            e.HasOne<AccessDoor>().WithMany().HasForeignKey(x => x.DoorId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AccessGroupUser>(e =>
        {
            e.ToTable("ACC_GroupUsers");
            e.HasKey(x => new { x.GroupId, x.UserId });
            e.HasOne<BridgeUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AccessRuleSync>(e =>
        {
            e.ToTable("ACC_RuleSync");
            e.HasKey(x => x.DeviceId);
            e.Property(x => x.LastError).HasMaxLength(500);
            e.HasIndex(x => x.LastCommandId);
            e.HasOne<Device>().WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AccessEvent>(e =>
        {
            e.ToTable("ACC_Events");
            e.Property(x => x.UserPin).HasMaxLength(32);
            e.Property(x => x.Direction).HasMaxLength(4);
            e.Property(x => x.AcknowledgedBy).HasMaxLength(64);
            e.HasIndex(x => new { x.DeviceId, x.TimeLocal, x.DoorNumber, x.EventCode, x.UserPin }).IsUnique();
            e.HasIndex(x => x.TimeUtc);
            e.HasIndex(x => new { x.IsAlarm, x.AcknowledgedUtc });
            e.HasOne<Device>().WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Cascade);
        });

        // ---------- SIM_ simulator ----------
        b.Entity<SimDevice>(e =>
        {
            e.ToTable("SIM_Devices");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(64);
            e.Property(x => x.SerialNumber).HasMaxLength(64);
            e.Property(x => x.Name).HasMaxLength(100);
            e.HasIndex(x => x.SerialNumber);
        });

        b.Entity<SimPerson>(e =>
        {
            e.ToTable("SIM_People");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(64);
            e.Property(x => x.UserId).HasMaxLength(32);
            e.Property(x => x.Name).HasMaxLength(100);
            e.HasIndex(x => x.UserId);
        });

        b.Entity<SimLogRecord>(e =>
        {
            e.ToTable("SIM_LogBuffer");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasMaxLength(64);
            e.Property(x => x.DeviceId).HasMaxLength(64);
            e.Property(x => x.UserId).HasMaxLength(32);
            e.HasIndex(x => new { x.DeviceId, x.OccurredUtc });
            e.HasIndex(x => x.OccurredUtc);
        });

        b.Entity<SimSetting>(e =>
        {
            e.ToTable("SIM_Settings");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(64);
        });

        // ---------- SYS_ system ----------
        b.Entity<OutboxEvent>(e =>
        {
            e.ToTable("SYS_Outbox");
            e.Property(x => x.Type).HasMaxLength(60);
            e.HasIndex(x => x.EventId).IsUnique();
            e.HasIndex(x => new { x.DeliveredUtc, x.NextAttemptUtc });
        });

        b.Entity<DeadLetter>(e =>
        {
            e.ToTable("SYS_DeadLetters");
            e.Property(x => x.Type).HasMaxLength(60);
            e.HasIndex(x => x.EventId);
        });

        b.Entity<AppUser>(e =>
        {
            e.ToTable("SYS_AppUsers");
            e.Property(x => x.UserName).HasMaxLength(64).IsRequired();
            e.HasIndex(x => x.UserName).IsUnique();
            e.Property(x => x.DisplayName).HasMaxLength(100);
            e.Property(x => x.DisplayNameAr).HasMaxLength(100);
            e.Property(x => x.Role).HasMaxLength(20);
            e.Property(x => x.Email).HasMaxLength(250);
            e.Property(x => x.Phone).HasMaxLength(50);
            e.Property(x => x.Qid).HasMaxLength(50);
            e.Property(x => x.CreatedBy).HasMaxLength(64);
            e.Property(x => x.UpdatedBy).HasMaxLength(64);
        });

        b.Entity<AuditEntry>(e =>
        {
            e.ToTable("SYS_AuditLog");
            e.Property(x => x.UserName).HasMaxLength(64);
            e.Property(x => x.Action).HasMaxLength(100);
            e.Property(x => x.Target).HasMaxLength(200);
            e.Property(x => x.IpAddress).HasMaxLength(45);
            e.HasIndex(x => x.AtUtc);
        });

        b.Entity<UiText>(e =>
        {
            e.ToTable("SYS_UiTexts");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(450);
            e.Property(x => x.English).HasMaxLength(1000);
            e.Property(x => x.Arabic).HasMaxLength(1000);
            e.Property(x => x.UpdatedBy).HasMaxLength(64);
        });

        b.Entity<AppSetting>(e =>
        {
            e.ToTable("SYS_Settings");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(120);
            e.Property(x => x.UpdatedBy).HasMaxLength(64);
        });

        b.Entity<ServiceHeartbeat>(e =>
        {
            e.ToTable("SYS_Heartbeats");
            e.HasKey(x => x.ServiceKey);
            e.Property(x => x.ServiceKey).HasMaxLength(120);
            e.Property(x => x.ServiceName).HasMaxLength(40);
            e.Property(x => x.MachineName).HasMaxLength(80);
            e.Property(x => x.Version).HasMaxLength(40);
        });

        b.Entity<SysLog>(e =>
        {
            e.ToTable("SYS_Logs");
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
            e.ToTable("SYS_ErrorLogs");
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
