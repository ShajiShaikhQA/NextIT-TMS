namespace NextIT.Middleware.Core.Entities;

public enum NotificationSeverity
{
    Info = 0,
    Warning = 1,
    Critical = 2
}

/// <summary>Something that needs a person's attention (bell icon). Table NTF_Notifications.</summary>
public class Notification
{
    public long Id { get; set; }

    /// <summary>e.g. "DevicePending", "DeviceOffline", "Error".</summary>
    public string Type { get; set; } = "";

    public NotificationSeverity Severity { get; set; }
    public string Title { get; set; } = "";
    public string? Message { get; set; }

    /// <summary>Page to open, e.g. /devices/5.</summary>
    public string? Link { get; set; }

    /// <summary>Identifies the situation (e.g. "device-offline:5") so it is raised once and resolved when it ends.</summary>
    public string? Key { get; set; }

    public long? DeviceId { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

    /// <summary>Set when the situation ended (device approved, device back online …).</summary>
    public DateTime? ResolvedUtc { get; set; }
}

/// <summary>Who has read which notification. Table NTF_Reads.</summary>
public class NotificationRead
{
    public long NotificationId { get; set; }
    public string UserName { get; set; } = "";
    public DateTime ReadUtc { get; set; } = DateTime.UtcNow;
}
