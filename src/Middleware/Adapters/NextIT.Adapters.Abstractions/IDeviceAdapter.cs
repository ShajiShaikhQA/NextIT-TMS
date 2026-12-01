namespace NextIT.Adapters;

/// <summary>What an adapter can do. The admin screens only offer options a device supports.</summary>
[Flags]
public enum AdapterCapabilities
{
    None = 0,

    /// <summary>Device calls the middleware (e.g. ZKTeco ADMS, Hikvision HTTP event push).</summary>
    Push = 1,

    /// <summary>Middleware reads logs from the device (e.g. Hikvision ISAPI, ZKTeco SDK).</summary>
    Pull = 2,

    /// <summary>Send employees, cards, PINs, biometric templates to the device.</summary>
    UserSync = 4,

    /// <summary>Open / lock doors remotely.</summary>
    DoorControl = 8,

    /// <summary>Reboot, set time, clear logs …</summary>
    DeviceCommands = 16
}

/// <summary>Connection details for one device, as stored by the middleware.</summary>
public sealed record DeviceEndpoint(
    long DeviceId,
    string SerialNumber,
    string Vendor,
    string? IpAddress,
    int? Port,
    string? UserName,
    string? Password,
    string TimeZone);

/// <summary>A log record as read from a device, before normalization.</summary>
public sealed record DeviceLogRecord(
    string SerialNumber,
    long DeviceLogId,
    string UserId,
    DateTime DeviceLocalTime,
    string PunchState,
    string VerifyMode,
    string EventType,
    string RawLine);

/// <summary>An employee to put on a device.</summary>
public sealed record DeviceUser(
    string UserId,
    string Name,
    string? CardNumber,
    string? Pin,
    bool IsActive,
    DateOnly? ValidUntil);

public sealed record DeviceCommandRequest(long CommandId, string Command, IReadOnlyDictionary<string, string> Arguments);

public sealed record DeviceCommandResult(long CommandId, bool Success, string? Message);

/// <summary>
/// One adapter per device brand and integration method. Everything after the adapter
/// (raw log → normalized event → de-duplication → outbox → TMS) is brand-neutral.
/// Push adapters also expose their own HTTP endpoints in the Gateway.
/// </summary>
public interface IDeviceAdapter
{
    /// <summary>Unique key, e.g. "zkteco-push", "hikvision-isapi".</summary>
    string Key { get; }

    /// <summary>Brand shown in the UI, e.g. "ZKTeco".</summary>
    string Vendor { get; }

    AdapterCapabilities Capabilities { get; }

    /// <summary>Pull: read logs after <paramref name="afterLogId"/>. Push adapters return an empty list.</summary>
    Task<IReadOnlyList<DeviceLogRecord>> FetchLogsAsync(DeviceEndpoint device, long afterLogId, CancellationToken ct);

    /// <summary>Send or update employees on the device.</summary>
    Task SendUsersAsync(DeviceEndpoint device, IReadOnlyList<DeviceUser> users, CancellationToken ct);

    /// <summary>Run a command now (Pull) or queue it for the next contact (Push).</summary>
    Task<DeviceCommandResult> SendCommandAsync(DeviceEndpoint device, DeviceCommandRequest command, CancellationToken ct);
}
