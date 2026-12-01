namespace NextIT.Middleware.Core.Entities;

/// <summary>Exactly what a device sent, stored unchanged for audit and re-processing.</summary>
public class RawDeviceLog
{
    public long Id { get; set; }
    public long DeviceId { get; set; }
    public Device? Device { get; set; }

    /// <summary>e.g. "ATTLOG", "OPERLOG", "ATTPHOTO", "AcsEvent".</summary>
    public string Kind { get; set; } = "";

    /// <summary>Raw payload (text). Binary payloads such as photos are stored elsewhere and referenced.</summary>
    public string Payload { get; set; } = "";

    public DateTime ReceivedUtc { get; set; } = DateTime.UtcNow;

    /// <summary>Set when the normalizer has turned this into events.</summary>
    public DateTime? ProcessedUtc { get; set; }
    public string? ProcessingError { get; set; }
}
