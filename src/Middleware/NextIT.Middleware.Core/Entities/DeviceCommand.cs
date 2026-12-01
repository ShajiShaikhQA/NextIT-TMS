namespace NextIT.Middleware.Core.Entities;

public enum CommandStatus
{
    Pending = 0,
    Sent = 1,
    Succeeded = 2,
    Failed = 3,
    Cancelled = 4
}

/// <summary>A command queued for a device (sync users, reboot, open door …), delivered on its next contact.</summary>
public class DeviceCommand
{
    public long Id { get; set; }
    public long DeviceId { get; set; }
    public Device? Device { get; set; }
    public string Command { get; set; } = "";
    public CommandStatus Status { get; set; } = CommandStatus.Pending;
    public string? Result { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? SentUtc { get; set; }
    public DateTime? CompletedUtc { get; set; }
}
