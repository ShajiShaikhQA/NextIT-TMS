using System.Globalization;
using System.Text;

namespace NextIT.Adapters.ZKTeco;

/// <summary>A time zone for a device: seven daily windows (Sunday … Saturday), empty = no access that day.</summary>
public sealed record ZkTimeZone(int Id, IReadOnlyList<(string From, string To)> Days, bool HolidaysApply);

/// <summary>One door's settings: number 1–4, seconds the lock stays released, seconds before a "held open" alarm.</summary>
public sealed record ZkDoorSettings(int Number, int UnlockSeconds, int HeldOpenSeconds);

/// <summary>A door event line from an access device ("rtlog" upload).</summary>
public sealed record ZkAccessEvent(DateTime Time, string Pin, int Door, int Event, string? Direction, int? Verify);

/// <summary>
/// ZKTeco access-control over Push (inBio / C3 style), for devices of type Access:
/// <list type="bullet">
/// <item>Rules to the device: <c>DATA UPDATE timezone</c>, <c>DATA UPDATE holiday</c>, <c>DATA UPDATE userauthorize</c>
///   (user → time zone + doors as a bit mask), <c>DATA DELETE &lt;table&gt; *</c> to clear a table first, and
///   <c>SET OPTIONS</c> for anti-passback and door times.</item>
/// <item>Door control: <c>CONTROL DEVICE 1 &lt;door&gt; 1 &lt;seconds&gt;</c> opens a door (255 = stays open), and
///   <c>SET OPTIONS Door&lt;n&gt;Mode=…</c> for lock-down / emergency open / normal.</item>
/// <item>Events from the device: <c>POST /iclock/cdata?table=rtlog</c>, one event per line as tab-separated key=value pairs
///   (time, pin, eventaddr = door, event = code, inoutstatus 0 = in / 1 = out, verifytype).</item>
/// </list>
/// Time windows are packed like the ZKTeco SDK: (HHmm from &lt;&lt; 16) | HHmm to; 0 = closed.
/// </summary>
public static class ZkAccessProtocol
{
    private static readonly string[] Day = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];

    // ---------- rules ----------

    public static string ClearCommand(string table) => $"DATA DELETE {table} *";

    public static string TimeZoneCommand(ZkTimeZone tz)
    {
        var sb = new StringBuilder($"DATA UPDATE timezone TimezoneId={tz.Id}");
        for (var i = 0; i < 7; i++)
        {
            var (from, to) = i < tz.Days.Count ? tz.Days[i] : ("", "");
            sb.Append('\t').Append(Day[i]).Append("Time1=").Append(EncodeWindow(from, to));
        }
        // Holiday type 1: closed when holidays apply, all day otherwise.
        sb.Append("\tHol1Time1=").Append(tz.HolidaysApply ? 0 : EncodeWindow("00:00", "23:59"));
        return sb.ToString();
    }

    public static string HolidayCommand(DateOnly date) =>
        $"DATA UPDATE holiday Holiday={date:yyyyMMdd}\tHolidayType=1\tLoop=1";

    /// <summary>A user may pass the doors in <paramref name="doorMask"/> (bit 0 = door 1) during time zone <paramref name="timeZoneId"/>.</summary>
    public static string AuthorizeCommand(string pin, int timeZoneId, int doorMask) =>
        $"DATA UPDATE userauthorize Pin={pin}\tAuthorizeTimezoneId={timeZoneId}\tAuthorizeDoorId={doorMask}";

    public static string OptionsCommand(bool antiPassback, IEnumerable<ZkDoorSettings> doors)
    {
        var parts = new List<string> { $"AntiPassback={(antiPassback ? 1 : 0)}" };
        foreach (var d in doors.OrderBy(d => d.Number))
        {
            parts.Add($"Door{d.Number}Drivertime={d.UnlockSeconds}");
            parts.Add($"Door{d.Number}Detectortime={d.HeldOpenSeconds}");
        }
        return "SET OPTIONS " + string.Join(",", parts);
    }

    /// <summary>Commands that carry access rules (a newer rule set replaces those not sent yet).</summary>
    public static bool IsRuleCommand(string command) =>
        command.StartsWith("DATA UPDATE timezone", StringComparison.OrdinalIgnoreCase) ||
        command.StartsWith("DATA UPDATE holiday", StringComparison.OrdinalIgnoreCase) ||
        command.StartsWith("DATA UPDATE userauthorize", StringComparison.OrdinalIgnoreCase) ||
        command.StartsWith("DATA DELETE timezone", StringComparison.OrdinalIgnoreCase) ||
        command.StartsWith("DATA DELETE holiday", StringComparison.OrdinalIgnoreCase) ||
        command.StartsWith("DATA DELETE userauthorize", StringComparison.OrdinalIgnoreCase) ||
        command.StartsWith("SET OPTIONS AntiPassback", StringComparison.OrdinalIgnoreCase);

    // ---------- door control ----------

    public static string OpenDoorCommand(int door, int seconds) => $"CONTROL DEVICE 1 {door} 1 {Math.Clamp(seconds, 1, 254)}";

    /// <summary>"Normal", "LockedDown" or "EmergencyOpen".</summary>
    public static string DoorModeCommand(int door, string mode) => $"SET OPTIONS Door{door}Mode={mode}";

    // ---------- time windows ----------

    public static int EncodeWindow(string? from, string? to)
    {
        if (!TryHhmm(from, out var f) || !TryHhmm(to, out var t)) return 0;
        return (f << 16) | t;
    }

    public static (string From, string To) DecodeWindow(int value)
    {
        if (value == 0) return ("", "");
        int f = value >> 16, t = value & 0xFFFF;
        return ($"{f / 100:00}:{f % 100:00}", $"{t / 100:00}:{t % 100:00}");
    }

    private static bool TryHhmm(string? s, out int value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(s) || !TimeOnly.TryParseExact(s.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) return false;
        value = t.Hour * 100 + t.Minute;
        return true;
    }

    // ---------- events ----------

    /// <summary>Reads an rtlog upload. Lines that cannot be read are counted in <paramref name="bad"/>.</summary>
    public static List<ZkAccessEvent> ParseRtLog(string body, out int bad)
    {
        bad = 0;
        var list = new List<ZkAccessEvent>();
        foreach (var raw in body.Split('\n'))
        {
            var line = raw.Trim('\r', ' ');
            if (line.Length == 0) continue;
            var f = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in line.Split('\t'))
            {
                var i = part.IndexOf('=');
                if (i > 0) f[part[..i].Trim()] = part[(i + 1)..].Trim();
            }
            if (!f.TryGetValue("time", out var ts) ||
                !DateTime.TryParseExact(ts, ZkPushProtocol.TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ||
                !f.TryGetValue("event", out var ev) || !int.TryParse(ev, out var code))
            {
                bad++;
                continue;
            }
            var pin = f.GetValueOrDefault("pin", "");
            if (pin == "0") pin = "";
            int.TryParse(f.GetValueOrDefault("eventaddr", "0"), out var door);
            string? dir = f.GetValueOrDefault("inoutstatus") switch { "0" => "In", "1" => "Out", _ => null };
            int? verify = int.TryParse(f.GetValueOrDefault("verifytype"), out var v) ? v : null;
            list.Add(new ZkAccessEvent(time, pin, door, code, dir, verify));
        }
        return list;
    }

    /// <summary>One rtlog line (the simulator writes these; useful for tests).</summary>
    public static string RtLogLine(ZkAccessEvent e) =>
        $"time={e.Time.ToString(ZkPushProtocol.TimeFormat, CultureInfo.InvariantCulture)}\tpin={(e.Pin.Length == 0 ? "0" : e.Pin)}\tcardno=0\teventaddr={e.Door}\tevent={e.Event}\tinoutstatus={(e.Direction == "Out" ? 1 : e.Direction == "In" ? 0 : 2)}\tverifytype={e.Verify ?? 0}";

    private static readonly Dictionary<int, string> EventNames = new()
    {
        [0] = "Access granted", [1] = "Access granted (normal-open time)", [4] = "Opened with emergency password",
        [5] = "Opened (normal-open time)", [7] = "Alarm cancelled", [8] = "Remote open", [9] = "Remote close / lock down",
        [20] = "Denied: punched again too soon", [21] = "Denied: door locked", [22] = "Denied: outside allowed time",
        [23] = "Denied: no access", [24] = "Anti-passback", [25] = "Denied: interlock", [27] = "Denied: user not registered",
        [28] = "Door held open", [29] = "Denied: user expired", [30] = "Denied: wrong password",
        [101] = "Duress (password)", [102] = "Door forced open", [103] = "Duress (fingerprint)",
        [200] = "Door opened", [201] = "Door closed", [202] = "Exit button", [204] = "Normal-open time ended",
        [205] = "Emergency open", [206] = "Device started"
    };

    public static string EventName(int code) => EventNames.TryGetValue(code, out var n) ? n : $"Event {code}";

    /// <summary>Alarms an operator should see and acknowledge.</summary>
    public static bool IsAlarm(int code) => code is 24 or 28 or 101 or 102 or 103 or 205;

    /// <summary>True for granted access, false for a denial, null for door / device events.</summary>
    public static bool? Granted(int code) => code switch
    {
        0 or 1 or 4 or 101 or 103 => true,
        >= 20 and <= 30 and not 28 => false,
        _ => null
    };
}
