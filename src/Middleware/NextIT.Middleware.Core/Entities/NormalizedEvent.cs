namespace NextIT.Middleware.Core.Entities;

/// <summary>One clean punch or access event, the same shape for every device brand.</summary>
public class NormalizedEvent
{
    public long Id { get; set; }

    /// <summary>Stable id sent to the TMS (idempotency key).</summary>
    public Guid EventId { get; set; } = Guid.NewGuid();

    public long DeviceId { get; set; }
    public Device? Device { get; set; }
    public string DeviceSerial { get; set; } = "";

    /// <summary>Log number on the device; with <see cref="DeviceSerial"/> it identifies a record uniquely.</summary>
    public long DeviceLogId { get; set; }

    /// <summary>Device log reset generation, so a device that restarts numbering does not collide.</summary>
    public int LogEpoch { get; set; }

    /// <summary>Employee / enroll number on the device.</summary>
    public string UserId { get; set; } = "";

    /// <summary>"Attendance" or "Access".</summary>
    public string EventType { get; set; } = "Attendance";

    /// <summary>Check-In, Check-Out, Break-Out, Break-In, OT-In, OT-Out (attendance) or In / Out (access).</summary>
    public string PunchState { get; set; } = "";

    /// <summary>Fingerprint, Face, Card, Password, Palm, Iris or a combination.</summary>
    public string VerifyMode { get; set; } = "";

    /// <summary>Time on the device clock, as the device reported it.</summary>
    public DateTime DeviceLocalTime { get; set; }

    /// <summary>The same moment in UTC (device time zone applied).</summary>
    public DateTime EventUtc { get; set; }

    public DateTime ReceivedUtc { get; set; } = DateTime.UtcNow;

    /// <summary>Same user punched again within the repeat window.</summary>
    public bool IsRepeat { get; set; }

    public long? RawDeviceLogId { get; set; }
}
