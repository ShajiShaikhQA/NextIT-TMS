namespace NextIT.Middleware.Core.Entities;

/// <summary>Approval state of a device. Only Approved devices count; Blocked devices are refused.</summary>
public enum DeviceStatus
{
    Pending = 0,
    Approved = 1,
    Blocked = 2
}

/// <summary>Whether Bridge currently hears from the device.</summary>
public enum ConnectionState
{
    NeverConnected = 0,
    Online = 1,
    Offline = 2
}

/// <summary>A physical or simulated terminal known to Bridge. Table DEV_Devices.</summary>
public class Device
{
    public long Id { get; set; }

    /// <summary>Serial number reported by the device (unique).</summary>
    public string SerialNumber { get; set; } = "";

    public string Name { get; set; } = "";

    /// <summary>Brand / adapter family, e.g. "ZKTeco", "Hikvision".</summary>
    public string Vendor { get; set; } = "";

    public string? Model { get; set; }
    public string? Firmware { get; set; }
    /// <summary>Push protocol version the device reports (ZKTeco "pushver").</summary>
    public string? PushVersion { get; set; }
    public string? IpAddress { get; set; }
    public string? Location { get; set; }

    /// <summary>"Push" (device calls Bridge) or "Pull" (Bridge calls the device).</summary>
    public string Protocol { get; set; } = "Push";

    /// <summary>"Attendance" or "Access".</summary>
    public string DeviceType { get; set; } = "Attendance";

    /// <summary>IANA time zone of the device clock, e.g. Asia/Qatar. Used to turn device times into UTC.</summary>
    public string TimeZone { get; set; } = "Asia/Qatar";

    public DeviceStatus Status { get; set; } = DeviceStatus.Pending;
    public string? ApprovedBy { get; set; }
    public DateTime? ApprovedUtc { get; set; }

    /// <summary>True for devices of the NextIT simulator.</summary>
    public bool IsSimulated { get; set; }

    /// <summary>Optional shared key the device must present (ZKTeco "comm key"), encrypted.</summary>
    public string? CommKeyProtected { get; set; }

    public ConnectionState Connection { get; set; } = ConnectionState.NeverConnected;
    public DateTime? LastSeenUtc { get; set; }
    public DateTime? LastHandshakeUtc { get; set; }
    public DateTime? OfflineSinceUtc { get; set; }

    /// <summary>First contact (or when it was added).</summary>
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedUtc { get; set; }
}

/// <summary>Online / offline history of a device. Table DEV_StatusHistory.</summary>
public class DeviceStatusChange
{
    public long Id { get; set; }
    public long DeviceId { get; set; }
    public Device? Device { get; set; }
    public ConnectionState State { get; set; }
    public DateTime ChangedUtc { get; set; } = DateTime.UtcNow;
}
