namespace NextIT.Middleware.Core.Entities;

/// <summary>Last sign of life from each middleware service (Web, Gateway, Worker), shown on the dashboard.</summary>
public class ServiceHeartbeat
{
    /// <summary>"Web", "Gateway" or "Worker" plus machine name.</summary>
    public string ServiceKey { get; set; } = "";
    public string ServiceName { get; set; } = "";
    public string MachineName { get; set; } = "";
    public string Version { get; set; } = "";
    public DateTime StartedUtc { get; set; }
    public DateTime LastSeenUtc { get; set; }
}
