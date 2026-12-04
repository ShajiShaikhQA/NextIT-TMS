namespace NextIT.Middleware.Core.Entities;

/// <summary>
/// One attendance line exactly as a device reported it (ZKTeco ATTLOG), before any interpretation.
/// Exact repeats (same device, user, time, state and verify mode) are stored once. Table EVT_Punches.
/// </summary>
public class DevicePunch
{
    public long Id { get; set; }
    public long DeviceId { get; set; }
    public Device? Device { get; set; }
    public long? RawLogId { get; set; }

    /// <summary>User ID on the device (ZKTeco "PIN").</summary>
    public string UserPin { get; set; } = "";

    /// <summary>Time on the device clock, as sent.</summary>
    public DateTime PunchTimeLocal { get; set; }

    /// <summary>The same moment in UTC, using the device's time zone.</summary>
    public DateTime PunchUtc { get; set; }

    /// <summary>0 Check-in, 1 Check-out, 2 Break-out, 3 Break-in, 4 OT-in, 5 OT-out.</summary>
    public int PunchState { get; set; }

    /// <summary>0 Password, 1 Fingerprint, 2 Card, 15 Face, 25 Palm …</summary>
    public int VerifyMode { get; set; }

    public string? WorkCode { get; set; }

    /// <summary>True when the device was not approved yet when the punch arrived.</summary>
    public bool FromPendingDevice { get; set; }

    public DateTime ReceivedUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>A photo taken by a device at a punch (ZKTeco ATTPHOTO). The file lives under the Bridge photos folder. Table EVT_Photos.</summary>
public class DevicePhoto
{
    public long Id { get; set; }
    public long DeviceId { get; set; }
    public Device? Device { get; set; }

    /// <summary>File name as the device sent it, e.g. 20261205093001-1001.jpg.</summary>
    public string FileName { get; set; } = "";

    /// <summary>Path below the photos folder.</summary>
    public string RelativePath { get; set; } = "";

    public string? UserPin { get; set; }
    public DateTime? TakenLocal { get; set; }
    public int SizeBytes { get; set; }
    public DateTime ReceivedUtc { get; set; } = DateTime.UtcNow;
}
