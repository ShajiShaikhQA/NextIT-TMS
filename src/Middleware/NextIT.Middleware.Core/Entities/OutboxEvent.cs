namespace NextIT.Middleware.Core.Entities;

/// <summary>An event waiting to be delivered to the TMS (transactional outbox).</summary>
public class OutboxEvent
{
    public long Id { get; set; }
    public Guid EventId { get; set; }
    public string Type { get; set; } = "";

    /// <summary>JSON body sent to the TMS.</summary>
    public string Payload { get; set; } = "";

    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? DeliveredUtc { get; set; }
    public int Attempts { get; set; }
    public DateTime? NextAttemptUtc { get; set; }
    public string? LastError { get; set; }
}

/// <summary>An outbox event that failed too often; kept for inspection and replay.</summary>
public class DeadLetter
{
    public long Id { get; set; }
    public Guid EventId { get; set; }
    public string Type { get; set; } = "";
    public string Payload { get; set; } = "";
    public int Attempts { get; set; }
    public string? LastError { get; set; }
    public DateTime DeadUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ReplayedUtc { get; set; }
}
