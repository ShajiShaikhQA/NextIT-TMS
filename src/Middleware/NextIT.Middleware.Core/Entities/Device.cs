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
    /// <summary>Arabic name, shown when the page is in Arabic (empty = the English name).</summary>
    public string? NameAr { get; set; }

    /// <summary>Brand / adapter family, e.g. "ZKTeco", "Hikvision".</summary>
    public string Vendor { get; set; } = "";

    public string? Model { get; set; }
    public string? Firmware { get; set; }
    /// <summary>Push protocol version the device reports (ZKTeco "pushver").</summary>
    public string? PushVersion { get; set; }
    /// <summary>The device's own IP address (reported by the device, or the address of its first contact).</summary>
    public string? IpAddress { get; set; }

    /// <summary>TCP port Bridge uses to reach the device in Pull mode (ZKTeco 4370, Hikvision 80 …). Not used in Push mode.</summary>
    public int? Port { get; set; }

    /// <summary>Address the last request came from (can differ from <see cref="IpAddress"/> behind NAT or for the simulator).</summary>
    public string? LastAddress { get; set; }

    public string? Location { get; set; }
    /// <summary>Arabic location, shown when the page is in Arabic.</summary>
    public string? LocationAr { get; set; }

    /// <summary>"Push" (device calls Bridge) or "Pull" (Bridge calls the device).</summary>
    public string Protocol { get; set; } = "Push";

    /// <summary>"Attendance" or "Access".</summary>
    public string DeviceType { get; set; } = "Attendance";

    /// <summary>Which way people pass the device: "In", "Out" or "InOut".</summary>
    public string Direction { get; set; } = "InOut";

    /// <summary>IANA time zone of the device clock, e.g. Asia/Qatar. Used to turn device times into UTC.</summary>
    public string TimeZone { get; set; } = "Asia/Qatar";

    public DeviceStatus Status { get; set; } = DeviceStatus.Pending;
    public string? ApprovedBy { get; set; }
    public DateTime? ApprovedUtc { get; set; }

    /// <summary>True for devices of the NextIT simulator.</summary>
    /// <summary>Access devices: a user must go out before going in again (and the other way round).</summary>
    public bool AntiPassback { get; set; }

    public bool IsSimulated { get; set; }

    /// <summary>Optional shared key the device must present (ZKTeco "comm key"), encrypted.</summary>
    public string? CommKeyProtected { get; set; }

    // Reported by the device (heartbeat INFO or the INFO command).
    public int? UserCount { get; set; }
    public int? FingerprintCount { get; set; }
    public int? FaceCount { get; set; }
    /// <summary>Attendance records stored on the device.</summary>
    public int? LogCount { get; set; }
    public int? LogCapacity { get; set; }
    public DateTime? InfoUpdatedUtc { get; set; }

    /// <summary>When an Admin last saved the details form. Until then, details the device reports fill the form.</summary>
    public DateTime? EditedUtc { get; set; }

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
