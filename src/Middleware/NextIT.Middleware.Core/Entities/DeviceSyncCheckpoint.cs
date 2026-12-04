namespace NextIT.Middleware.Core.Entities;

/// <summary>Where the last Pull read stopped, per device and data kind.</summary>
public class DeviceSyncCheckpoint
{
    public long Id { get; set; }
    public long DeviceId { get; set; }
    public Device? Device { get; set; }
    public string Kind { get; set; } = "ATTLOG";
    public long LastLogId { get; set; }
    public DateTime? LastLogTimeUtc { get; set; }
    public int LogEpoch { get; set; }

    /// <summary>Last ZKTeco push "Stamp" the device reported for this table.</summary>
    public string? Stamp { get; set; }
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
}
