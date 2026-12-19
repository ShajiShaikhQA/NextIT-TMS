using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NextIT.Adapters.ZKTeco;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Access;
using NextIT.Middleware.Infrastructure.Configuration;
using NextIT.Middleware.Infrastructure.Notifications;
using NextIT.Middleware.Infrastructure.Persistence;
using NextIT.Middleware.Infrastructure.Users;

namespace NextIT.Middleware.Infrastructure.Devices;

/// <summary>Who is calling: serial number from the URL, address of the connection, push version.</summary>
public sealed record DeviceContact(string Serial, string? IpAddress, string? PushVersion);

/// <summary>
/// Everything the Gateway does with a device request (ZKTeco Push today). Every contact registers or updates the device;
/// an unknown device is added as Pending and an Admin is notified. Data from Pending devices is kept;
/// Blocked devices get no answer but "blocked" (the caller returns HTTP 403).
/// </summary>
public sealed partial class DeviceIngestService(MiddlewareDbContext db, NotificationService notifications, UserEnrollmentService enrollments,
    AccessEventService accessEvents, AccessRuleService accessRules, ILogger<DeviceIngestService> log)
{
    public const int MaxCommandsPerHeartbeat = 50;

    // ---------- contact ----------

    /// <summary>Finds or registers the device and marks it online.</summary>
    public async Task<Device> TouchAsync(DeviceContact c, bool handshake, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var device = await db.Devices.FirstOrDefaultAsync(x => x.SerialNumber == c.Serial, ct);
        if (device is null)
        {
            device = new Device
            {
                SerialNumber = c.Serial, Name = c.Serial, Vendor = "ZKTeco", Protocol = "Push",
                Status = DeviceStatus.Pending, IpAddress = c.IpAddress, PushVersion = c.PushVersion, CreatedUtc = now
            };
            db.Devices.Add(device);
            try
            {
                await db.SaveChangesAsync(ct);
                // Ask the new device who it is (model, firmware, IP …) so the Admin can decide.
                db.DeviceCommands.Add(new DeviceCommand { DeviceId = device.Id, Command = "INFO", CreatedBy = "Bridge" });
                await db.SaveChangesAsync(ct);
                log.LogInformation("New device {Serial} connected from {Ip}; waiting for approval", c.Serial, c.IpAddress);
                await notifications.RaiseAsync("DevicePending", NotificationSeverity.Warning,
                    $"New device {c.Serial} is waiting for approval",
                    $"First contact from {c.IpAddress ?? "unknown address"}. Approve it to count its punches.",
                    $"/devices/{device.Id}", $"device-pending:{device.Id}", device.Id, ct);
            }
            catch (DbUpdateException)
            {
                // The same device registered on a parallel request; use that row.
                db.ChangeTracker.Clear();
                device = await db.Devices.FirstAsync(x => x.SerialNumber == c.Serial, ct);
            }
        }

        device.LastSeenUtc = now;
        // Whatever it was listed as, a device that calls the Gateway uses Push.
        device.Protocol = "Push";
        if (!string.IsNullOrEmpty(c.IpAddress))
        {
            device.LastAddress = c.IpAddress;
            device.IpAddress ??= c.IpAddress;
        }
        if (!string.IsNullOrEmpty(c.PushVersion)) device.PushVersion = Trim(c.PushVersion, 20);
        if (handshake) device.LastHandshakeUtc = now;

        var cameBack = device.Connection == ConnectionState.Offline;
        if (device.Connection != ConnectionState.Online)
        {
            device.Connection = ConnectionState.Online;
            device.OfflineSinceUtc = null;
            db.DeviceStatusChanges.Add(new DeviceStatusChange { DeviceId = device.Id, State = ConnectionState.Online, ChangedUtc = now });
        }
        await db.SaveChangesAsync(ct);

        if (cameBack)
        {
            log.LogInformation("Device {Serial} ({Name}) is back online", device.SerialNumber, device.Name);
            await notifications.ResolveAsync($"device-offline:{device.Id}", ct);
        }
        return device;
    }

    // ---------- handshake ----------

    /// <summary>Returns the options text for the device, or null when the device is blocked.</summary>
    public async Task<string?> HandshakeAsync(DeviceContact c, CancellationToken ct)
    {
        var device = await TouchAsync(c, handshake: true, ct);
        if (device.Status == DeviceStatus.Blocked) return null;

        var stamps = await db.DeviceSyncCheckpoints.AsNoTracking().Where(x => x.DeviceId == device.Id)
            .ToDictionaryAsync(x => x.Kind, x => x.Stamp ?? "0", ct);
        log.LogInformation("Device {Serial} handshake from {Ip} (push {PushVersion})", c.Serial, c.IpAddress, c.PushVersion);
        return ZkPushProtocol.Options(c.Serial, new PushOptions
        {
            AttLogStamp = stamps.GetValueOrDefault("ATTLOG", "0"),
            OpLogStamp = stamps.GetValueOrDefault("OPERLOG", "0"),
            PhotoStamp = stamps.GetValueOrDefault("ATTPHOTO", "0"),
            TimeZoneHours = DeviceTime.OffsetHours(device.TimeZone)
        });
    }

    // ---------- data upload ----------

    /// <summary>
    /// Stores an upload (ATTLOG, OPERLOG …) exactly as received; ATTLOG lines also become EVT_Punches rows.
    /// Returns the number of lines for the "OK: n" answer, or null when the device is blocked.
    /// </summary>
    public async Task<int?> ReceiveTableAsync(DeviceContact c, string? table, string? stamp, string body, CancellationToken ct)
    {
        var device = await TouchAsync(c, handshake: false, ct);
        if (device.Status == DeviceStatus.Blocked) return null;

        var kind = string.IsNullOrWhiteSpace(table) ? "UNKNOWN" : Trim(table.Trim().ToUpperInvariant(), 30)!;
        var raw = new RawDeviceLog { DeviceId = device.Id, Kind = kind, Payload = body };
        db.RawDeviceLogs.Add(raw);
        await db.SaveChangesAsync(ct);

        var lines = ZkPushProtocol.CountLines(body);
        if (kind == "ATTLOG")
        {
            var (added, repeats, bad) = await SavePunchesAsync(device, raw.Id, body, ct);
            log.LogInformation("Device {Serial}: {Lines} punch line(s) received, {Added} new, {Repeats} repeated", device.SerialNumber, lines, added, repeats);
            if (bad > 0) log.LogWarning("Device {Serial}: {Bad} ATTLOG line(s) could not be read (kept in EVT_RawLogs #{RawId})", device.SerialNumber, bad, raw.Id);
        }
        else if (kind == "RTLOG")
        {
            var (added, repeats, bad) = await accessEvents.HandleRtLogAsync(device, raw.Id, body, ct);
            log.LogInformation("Device {Serial}: {Lines} door event(s) received, {Added} new, {Repeats} repeated", device.SerialNumber, lines, added, repeats);
            if (bad > 0) log.LogWarning("Device {Serial}: {Bad} rtlog line(s) could not be read (kept in EVT_RawLogs #{RawId})", device.SerialNumber, bad, raw.Id);
        }
        else if (kind == "OPERLOG")
        {
            log.LogInformation("Device {Serial}: OPERLOG upload with {Lines} line(s) stored", device.SerialNumber, lines);
            await enrollments.HandleOperLogAsync(device, body, ct);
        }
        else
        {
            log.LogInformation("Device {Serial}: {Table} upload with {Lines} line(s) stored", device.SerialNumber, kind, lines);
        }

        if (!string.IsNullOrWhiteSpace(stamp)) await SaveStampAsync(device.Id, kind, stamp, ct);
        return lines;
    }

    private async Task<(int Added, int Repeats, int Bad)> SavePunchesAsync(Device device, long rawId, string body, CancellationToken ct)
    {
        var parsed = ZkPushProtocol.ParseAttLog(body, out var bad);
        if (parsed.Count == 0) return (0, 0, bad);

        var min = parsed.Min(x => x.Time);
        var max = parsed.Max(x => x.Time);
        var existing = await db.DevicePunches.AsNoTracking()
            .Where(p => p.DeviceId == device.Id && p.PunchTimeLocal >= min && p.PunchTimeLocal <= max)
            .Select(p => new { p.UserPin, p.PunchTimeLocal, p.PunchState, p.VerifyMode })
            .ToListAsync(ct);
        var seen = existing.Select(k => (k.UserPin, k.PunchTimeLocal, k.PunchState, k.VerifyMode)).ToHashSet();

        var now = DateTime.UtcNow;
        var rows = new List<DevicePunch>();
        foreach (var l in parsed)
        {
            var pin = Trim(l.Pin, 32)!;
            if (!seen.Add((pin, l.Time, l.Status, l.Verify))) continue;
            rows.Add(new DevicePunch
            {
                DeviceId = device.Id, RawLogId = rawId, UserPin = pin, PunchTimeLocal = l.Time,
                PunchUtc = DeviceTime.ToUtc(l.Time, device.TimeZone), PunchState = l.Status, VerifyMode = l.Verify,
                WorkCode = Trim(l.WorkCode, 32), FromPendingDevice = device.Status == DeviceStatus.Pending, ReceivedUtc = now
            });
        }

        if (rows.Count == 0) return (0, parsed.Count, bad);
        db.DevicePunches.AddRange(rows);
        try
        {
            await db.SaveChangesAsync(ct);
            return (rows.Count, parsed.Count - rows.Count, bad);
        }
        catch (DbUpdateException)
        {
            // A parallel upload saved some of the same lines; save one by one and skip repeats.
            db.ChangeTracker.Clear();
            var added = 0;
            foreach (var r in rows)
            {
                db.DevicePunches.Add(r);
                try { await db.SaveChangesAsync(ct); added++; }
                catch (DbUpdateException) { db.ChangeTracker.Clear(); }
            }
            return (added, parsed.Count - added, bad);
        }
    }

    private async Task SaveStampAsync(long deviceId, string kind, string stamp, CancellationToken ct)
    {
        var cp = await db.DeviceSyncCheckpoints.FirstOrDefaultAsync(x => x.DeviceId == deviceId && x.Kind == kind, ct);
        if (cp is null) db.DeviceSyncCheckpoints.Add(cp = new DeviceSyncCheckpoint { DeviceId = deviceId, Kind = kind });
        cp.Stamp = Trim(stamp.Trim(), 40);
        cp.UpdatedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    // ---------- photo ----------

    /// <summary>Saves an ATTPHOTO upload to the photos folder. Returns false when the device is blocked.</summary>
    public async Task<bool> ReceivePhotoAsync(DeviceContact c, byte[] body, CancellationToken ct)
    {
        var device = await TouchAsync(c, handshake: false, ct);
        if (device.Status == DeviceStatus.Blocked) return false;

        var photo = ZkPushProtocol.ParsePhoto(body);
        if (photo is null)
        {
            log.LogWarning("Device {Serial}: photo upload of {Bytes} bytes could not be read", device.SerialNumber, body.Length);
            return true;
        }

        var now = DateTime.UtcNow;
        var name = SafeName(Path.GetFileName(photo.FileName));
        if (name.Length == 0) name = $"{now:yyyyMMddHHmmssfff}.jpg";
        var relative = Path.Combine(SafeName(device.SerialNumber), now.ToString("yyyy-MM"), name);
        var full = Path.Combine(MiddlewarePaths.PhotosFolder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        await File.WriteAllBytesAsync(full, photo.Image, ct);

        var (taken, pin) = ZkPushProtocol.ParsePhotoName(name);
        db.DevicePhotos.Add(new DevicePhoto
        {
            DeviceId = device.Id, FileName = name, RelativePath = relative, UserPin = Trim(pin, 32), TakenLocal = taken, SizeBytes = photo.Image.Length, ReceivedUtc = now
        });
        db.RawDeviceLogs.Add(new RawDeviceLog
        {
            DeviceId = device.Id, Kind = "ATTPHOTO",
            Payload = string.Join("\n", photo.Headers.Select(h => $"{h.Key}={h.Value}")) + $"\n<{photo.Image.Length} bytes saved as {relative}>"
        });
        await db.SaveChangesAsync(ct);
        return true;
    }

    // ---------- heartbeat and commands ----------

    /// <summary>
    /// Answer to a heartbeat: "OK", or the waiting commands. Approved devices get all commands; devices waiting for
    /// approval only get read-only ones (INFO). <paramref name="info"/> is the heartbeat INFO= parameter. Null when blocked.
    /// </summary>
    public async Task<string?> HeartbeatAsync(DeviceContact c, string? info, CancellationToken ct)
    {
        var device = await TouchAsync(c, handshake: false, ct);
        if (device.Status == DeviceStatus.Blocked) return null;

        if (ZkPushProtocol.ParseHeartbeatInfo(info) is { } facts)
        {
            ApplyInfo(device, facts);
            await db.SaveChangesAsync(ct);
        }

        var pending = await db.DeviceCommands
            .Where(x => x.DeviceId == device.Id && x.Status == CommandStatus.Pending)
            .OrderBy(x => x.Id).Take(MaxCommandsPerHeartbeat * 2).ToListAsync(ct);
        var commands = pending
            .Where(x => device.Status == DeviceStatus.Approved || ZkPushProtocol.IsReadOnlyCommand(x.Command))
            .Take(MaxCommandsPerHeartbeat).ToList();
        if (commands.Count == 0) return "OK";

        var now = DateTime.UtcNow;
        foreach (var cmd in commands) { cmd.Status = CommandStatus.Sent; cmd.SentUtc = now; }
        await db.SaveChangesAsync(ct);
        var sentIds = commands.Select(x => x.Id).ToList();
        await UserSyncService.MarkSentAsync(db, sentIds, ct);
        await AccessRuleService.MarkSentAsync(db, device.Id, sentIds, ct);
        log.LogInformation("Device {Serial}: sent {Count} command(s): {Commands}", device.SerialNumber, commands.Count,
            string.Join(", ", commands.Select(x => x.Command.Length > 40 ? x.Command[..40] + "…" : x.Command)));
        return ZkPushProtocol.FormatCommands(commands.Select(x => (x.Id, x.Command)));
    }

    /// <summary>Records command results. Returns the number of results, or null when the device is blocked.</summary>
    public async Task<int?> CommandRepliesAsync(DeviceContact c, string body, CancellationToken ct)
    {
        var device = await TouchAsync(c, handshake: false, ct);
        if (device.Status == DeviceStatus.Blocked) return null;

        var replies = ZkPushProtocol.ParseCommandReplies(body);
        var gotInfo = false;
        foreach (var r in replies)
        {
            var cmd = await db.DeviceCommands.FirstOrDefaultAsync(x => x.Id == r.Id && x.DeviceId == device.Id, ct);
            if (cmd is null) continue;
            cmd.Status = r.Return == 0 ? CommandStatus.Succeeded : CommandStatus.Failed;
            cmd.CompletedUtc = DateTime.UtcNow;
            cmd.Result = Trim(r.Data.Count == 0 ? $"Return={r.Return}" : $"Return={r.Return}; " + string.Join("; ", r.Data.Select(d => $"{d.Key}={d.Value}")), 2000);

            if (r.Command.Equals("INFO", StringComparison.OrdinalIgnoreCase) && r.Return == 0)
            {
                if (r.Data.TryGetValue("DeviceName", out var model)) device.Model = Trim(model, 60);
                if (r.Data.TryGetValue("MaxAttLogCount", out var cap) && int.TryParse(cap, out var capacity)) device.LogCapacity = capacity;
                ApplyInfo(device, ZkPushProtocol.FromInfoReply(r.Data));
                ApplyReportedDetails(device, r.Data);
                gotInfo = true;
            }
            await UserSyncService.ApplyResultAsync(db, cmd, ct);
            await AccessRuleService.ApplyResultAsync(db, cmd, ct);
            if (cmd.Status == CommandStatus.Failed)
                log.LogWarning("Device {Serial}: command {Command} (#{Id}) failed with Return={Return}", device.SerialNumber, cmd.Command, cmd.Id, r.Return);
        }
        await db.SaveChangesAsync(ct);

        // Now that the device said what it is: an approved access device that never had the rules gets them (and its doors).
        if (gotInfo && device.Status == DeviceStatus.Approved && AccessRuleService.IsAccessDevice(device)
            && !await db.AccessRuleSyncs.AnyAsync(s => s.DeviceId == device.Id, ct))
        {
            await accessRules.DeviceChangedAsync(device.Id, "Bridge", ct);
        }
        return replies.Count;
    }

    // ---------- device facts ----------

    private static void ApplyInfo(Device device, DeviceInfo info)
    {
        if (info.Firmware is { Length: > 0 } fw) device.Firmware = Trim(fw, 60);
        if (info.IpAddress is { Length: > 0 } ip) device.IpAddress = Trim(ip, 45);
        if (info.Users is { } u) device.UserCount = u;
        if (info.Fingerprints is { } f) device.FingerprintCount = f;
        if (info.Faces is { } fc) device.FaceCount = fc;
        if (info.Logs is { } l) device.LogCount = l;
        device.InfoUpdatedUtc = DateTime.UtcNow;
    }

    /// <summary>
    /// Name, location, use, direction and time zone that a device reports (the NextIT simulator sends them as NextIT.* lines).
    /// They fill the details until an Admin saves the details form; after that the Admin's values stay.
    /// </summary>
    private static void ApplyReportedDetails(Device device, IReadOnlyDictionary<string, string> data)
    {
        if (data.ContainsKey("NextIT.Name")) device.IsSimulated = true;
        if (device.EditedUtc is not null) return;
        if (data.TryGetValue("NextIT.Name", out var name) && name.Length > 0) device.Name = Trim(name, 100)!;
        if (data.TryGetValue("NextIT.Location", out var loc) && loc.Length > 0) device.Location = Trim(loc, 120);
        if (data.TryGetValue("NextIT.Type", out var type) && type is "Attendance" or "Access" or "Enroll") device.DeviceType = type;
        if (data.TryGetValue("NextIT.Direction", out var dir) && dir is "In" or "Out" or "InOut") device.Direction = dir;
        if (data.TryGetValue("NextIT.TimeZone", out var tz) && DeviceTime.IsKnown(tz)) device.TimeZone = tz;
    }

    // ---------- helpers ----------

    [GeneratedRegex("[^A-Za-z0-9._-]")]
    private static partial Regex UnsafeChars();

    private static string SafeName(string s) => UnsafeChars().Replace(s, "_").Trim('.');

    private static string? Trim(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];

    public static string Text(byte[] bytes) => Encoding.UTF8.GetString(bytes);
}
