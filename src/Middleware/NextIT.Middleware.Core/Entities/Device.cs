namespace NextIT.Middleware.Core.Entities;

/// <summary>A physical or simulated terminal known to the middleware.</summary>
public class Device
{
    public long Id { get; set; }

    /// <summary>Serial number reported by the device (unique).</summary>
    public string SerialNumber { get; set; } = "";

    public string Name { get; set; } = "";

    /// <summary>Brand / adapter family, e.g. "ZKTeco", "Hikvision", "Simulator".</summary>
    public string Vendor { get; set; } = "";

    public string? Model { get; set; }
    public string? Firmware { get; set; }
    public string? IpAddress { get; set; }
    public string? Location { get; set; }

    /// <summary>"Push" (device calls us) or "Pull" (we call the device).</summary>
    public string Protocol { get; set; } = "Push";

    /// <summary>"Attendance" or "Access".</summary>
    public string DeviceType { get; set; } = "Attendance";

    /// <summary>IANA time zone of the device clock, e.g. Asia/Qatar.</summary>
    public string TimeZone { get; set; } = "Asia/Qatar";

    /// <summary>Only approved devices may deliver data.</summary>
    public bool IsApproved { get; set; }

    /// <summary>Optional shared key the device must present (ZKTeco "comm key").</summary>
    public string? CommKeyProtected { get; set; }

    public DateTime? LastSeenUtc { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedUtc { get; set; }
}
