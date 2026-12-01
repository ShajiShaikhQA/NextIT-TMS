namespace NextIT.Middleware.Core.Entities;

public enum AlertSeverity
{
    Info = 0,
    Warning = 1,
    Critical = 2
}

/// <summary>Something an operator should look at: device offline, buffer full, upload failures …</summary>
public class Alert
{
    public long Id { get; set; }
    public long? DeviceId { get; set; }
    public Device? Device { get; set; }
    public AlertSeverity Severity { get; set; }
    public string Code { get; set; } = "";
    public string Message { get; set; } = "";
    public DateTime RaisedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? AcknowledgedUtc { get; set; }
    public string? AcknowledgedBy { get; set; }
}
