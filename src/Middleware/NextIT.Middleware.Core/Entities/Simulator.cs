namespace NextIT.Middleware.Core.Entities;

/// <summary>
/// A record of the NextIT simulator, kept in the Bridge database so every browser and every colleague
/// sees the same simulated hardware. <see cref="Data"/> holds the simulator's own JSON for the record;
/// the other columns are copied out of it for searching and listing.
/// Bridge's device tables never read these: simulated devices reach Bridge only through the device protocol.
/// </summary>
public interface ISimRecord
{
    string Id { get; set; }
    string Data { get; set; }
    DateTime UpdatedUtc { get; set; }
}

/// <summary>A simulated terminal. Table SIM_Devices.</summary>
public class SimDevice : ISimRecord
{
    public string Id { get; set; } = "";
    public string SerialNumber { get; set; } = "";
    public string Name { get; set; } = "";
    public string Data { get; set; } = "{}";
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>A sample person who stands at the simulated devices (name, user ID, photo, credentials). Table SIM_People.</summary>
public class SimPerson : ISimRecord
{
    public string Id { get; set; } = "";
    public string UserId { get; set; } = "";
    public string Name { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public string Data { get; set; } = "{}";
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>A punch attempt on a simulated device, with its attendance log when one was made (the device's log memory). Table SIM_LogBuffer.</summary>
public class SimLogRecord : ISimRecord
{
    public string Id { get; set; } = "";
    public string DeviceId { get; set; } = "";
    public string? UserId { get; set; }
    public int? LogNo { get; set; }
    public bool? Sent { get; set; }
    /// <summary>When the attempt happened (real time, UTC); keeps the simulator's newest-first order.</summary>
    public DateTime OccurredUtc { get; set; }
    public string Data { get; set; } = "{}";
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>A simulator setting stored as one JSON value: protocol, access control, activity log. Table SIM_Settings.</summary>
public class SimSetting
{
    public string Key { get; set; } = "";
    public string Data { get; set; } = "{}";
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
}
