using System.Globalization;
using System.Text;

namespace NextIT.Adapters.ZKTeco;

/// <summary>One ATTLOG line: PIN, time, status, verify mode, work code.</summary>
public sealed record AttLogLine(string Pin, DateTime Time, int Status, int Verify, string? WorkCode);

/// <summary>A device's answer to a command: "ID=12&amp;Return=0&amp;CMD=INFO" plus any data lines that follow.</summary>
public sealed record CommandReply(long Id, int Return, string Command, IReadOnlyDictionary<string, string> Data);

/// <summary>An ATTPHOTO upload: header fields (PIN = file name, SN, size, CMD) and the image bytes.</summary>
public sealed record PhotoUpload(IReadOnlyDictionary<string, string> Headers, byte[] Image)
{
    public string FileName => Headers.TryGetValue("PIN", out var v) ? v : "";
}

/// <summary>Device facts from the heartbeat "INFO=" parameter or the INFO command.</summary>
public sealed record DeviceInfo(string? Firmware, int? Users, int? Fingerprints, int? Logs, string? IpAddress, int? Faces);

/// <summary>An operation an Admin can start from the device page, and the command text it sends.</summary>
public sealed record DeviceOperation(string Key, string Label, string Help, bool ReadOnly);

/// <summary>A user record from OPERLOG ("USER PIN=…") or for a DATA UPDATE USERINFO command.</summary>
public sealed record ZkUser(string Pin, string? Name, int Privilege, string? Password, string? Card);

/// <summary>A biometric template: Type "Finger" (Index = finger 0–9), "Face" or "Palm".</summary>
public sealed record ZkTemplate(string Pin, string Type, int Index, string Template);

/// <summary>Users and templates found in an OPERLOG upload. Operation-log lines ("OPLOG …") are ignored.</summary>
public sealed record OperLog(IReadOnlyList<ZkUser> Users, IReadOnlyList<ZkTemplate> Templates);

/// <summary>Values Bridge sends back on the handshake.</summary>
public sealed record PushOptions
{
    public string AttLogStamp { get; init; } = "0";
    public string OpLogStamp { get; init; } = "0";
    public string PhotoStamp { get; init; } = "0";
    /// <summary>Seconds between heartbeats.</summary>
    public int Delay { get; init; } = 10;
    /// <summary>Seconds to wait before retrying after an error.</summary>
    public int ErrorDelay { get; init; } = 30;
    /// <summary>Minutes between batch uploads when not in real-time mode.</summary>
    public int TransInterval { get; init; } = 1;
    public bool Realtime { get; init; } = true;
    /// <summary>UTC offset of the device's time zone, in whole hours.</summary>
    public int TimeZoneHours { get; init; } = 3;
}

/// <summary>
/// ZKTeco Push (ADMS, "/iclock/...") message formats. Pure functions, no I/O, so they are unit tested.
///   GET  /iclock/cdata?SN=…&amp;options=all        handshake → <see cref="Options"/>
///   POST /iclock/cdata?SN=…&amp;table=ATTLOG       punches   → <see cref="ParseAttLog"/>, answer "OK: n"
///   POST /iclock/fdata?SN=…&amp;table=ATTPHOTO     photo     → <see cref="ParsePhoto"/>
///   GET  /iclock/getrequest?SN=…                heartbeat → "OK" or <see cref="FormatCommands"/>
///   POST /iclock/devicecmd?SN=…                 results   → <see cref="ParseCommandReplies"/>
/// </summary>
public static class ZkPushProtocol
{
    public const string TimeFormat = "yyyy-MM-dd HH:mm:ss";

    public static string Options(string serial, PushOptions o)
    {
        var lines = new[]
        {
            $"GET OPTION FROM: {serial}",
            $"ATTLOGStamp={o.AttLogStamp}",
            $"OPERLOGStamp={o.OpLogStamp}",
            $"ATTPHOTOStamp={o.PhotoStamp}",
            // Older firmware reads the short names.
            $"Stamp={o.AttLogStamp}",
            $"OpStamp={o.OpLogStamp}",
            $"PhotoStamp={o.PhotoStamp}",
            $"ErrorDelay={o.ErrorDelay}",
            $"Delay={o.Delay}",
            "TransTimes=00:00;14:05",
            $"TransInterval={o.TransInterval}",
            "TransFlag=TransData AttLog OpLog AttPhoto EnrollUser ChgUser EnrollFP ChgFP UserPic",
            $"TimeZone={o.TimeZoneHours}",
            $"Realtime={(o.Realtime ? 1 : 0)}",
            "Encrypt=None"
        };
        return string.Join("\n", lines) + "\n";
    }

    /// <summary>Parses ATTLOG lines (tab separated). Lines that cannot be read are counted in <paramref name="badLines"/>.</summary>
    public static IReadOnlyList<AttLogLine> ParseAttLog(string body, out int badLines)
    {
        var result = new List<AttLogLine>();
        badLines = 0;
        foreach (var raw in body.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Trim().Length == 0) continue;
            var f = line.Split('\t');
            if (f.Length < 2 ||
                string.IsNullOrWhiteSpace(f[0]) ||
                !DateTime.TryParseExact(f[1].Trim(), TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            {
                badLines++;
                continue;
            }
            result.Add(new AttLogLine(
                f[0].Trim(),
                time,
                f.Length > 2 && int.TryParse(f[2], out var st) ? st : 0,
                f.Length > 3 && int.TryParse(f[3], out var vf) ? vf : 0,
                f.Length > 4 && f[4].Trim() is { Length: > 0 } wc && wc != "0" ? wc : null));
        }
        return result;
    }

    /// <summary>Number of non-empty lines, for the "OK: n" answer.</summary>
    public static int CountLines(string body) => body.Split('\n').Count(l => l.Trim().Length > 0);

    /// <summary>Commands for the heartbeat answer: one "C:&lt;id&gt;:&lt;command&gt;" line each.</summary>
    public static string FormatCommands(IEnumerable<(long Id, string Command)> commands)
    {
        var sb = new StringBuilder();
        foreach (var (id, cmd) in commands) sb.Append("C:").Append(id).Append(':').Append(cmd).Append('\n');
        return sb.Length == 0 ? "OK" : sb.ToString();
    }

    /// <summary>
    /// Parses command results. Each result starts with an "ID=…&amp;Return=…&amp;CMD=…" line; the lines after it
    /// (until the next ID= line) are data such as "~DeviceName=…" or "FWVersion=…" for INFO.
    /// </summary>
    public static IReadOnlyList<CommandReply> ParseCommandReplies(string body)
    {
        var replies = new List<CommandReply>();
        long id = 0; int ret = 0; string cmd = ""; Dictionary<string, string>? data = null;

        void Flush()
        {
            if (data is not null) replies.Add(new CommandReply(id, ret, cmd, data));
        }

        foreach (var raw in body.Replace('\0', '\n').Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith("ID=", StringComparison.OrdinalIgnoreCase))
            {
                Flush();
                var parts = line.Split('&').Select(p => p.Split('=', 2)).Where(p => p.Length == 2)
                    .ToDictionary(p => p[0].Trim(), p => p[1].Trim(), StringComparer.OrdinalIgnoreCase);
                id = parts.TryGetValue("ID", out var i) && long.TryParse(i, out var li) ? li : 0;
                ret = parts.TryGetValue("Return", out var r) && int.TryParse(r, out var ri) ? ri : -1;
                cmd = parts.TryGetValue("CMD", out var c) ? c : "";
                data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
            else if (data is not null)
            {
                var kv = line.Split('=', 2);
                if (kv.Length == 2) data[kv[0].Trim().TrimStart('~')] = kv[1].Trim();
            }
        }
        Flush();
        return replies;
    }

    /// <summary>Splits an ATTPHOTO body into the text header (before the first \0) and the image bytes.</summary>
    public static PhotoUpload? ParsePhoto(byte[] body)
    {
        var zero = Array.IndexOf(body, (byte)0);
        if (zero <= 0) return null;
        var header = Encoding.ASCII.GetString(body, 0, zero);
        var fields = header.Split('\n')
            .Select(l => l.Trim().Split('=', 2))
            .Where(p => p.Length == 2)
            .GroupBy(p => p[0].Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First()[1].Trim(), StringComparer.OrdinalIgnoreCase);
        var image = body[(zero + 1)..];
        return image.Length == 0 ? null : new PhotoUpload(fields, image);
    }

    /// <summary>
    /// Reads user and time from a photo name such as "20261205093001-1001.jpg" (time-PIN).
    /// Returns nulls when the name has another shape.
    /// </summary>
    public static (DateTime? Taken, string? Pin) ParsePhotoName(string fileName)
    {
        var name = Path.GetFileNameWithoutExtension(fileName);
        var dash = name.IndexOf('-');
        if (dash != 14) return (null, null);
        var ok = DateTime.TryParseExact(name[..14], "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t);
        var pin = name[(dash + 1)..];
        return (ok ? t : null, pin.Length > 0 ? pin : null);
    }

    /// <summary>
    /// Parses the heartbeat parameter INFO=firmware,users,fingerprints,records,ip,fpVersion,faceVersion,faceTemplates,faces[,...].
    /// Missing or unreadable fields are null.
    /// </summary>
    public static DeviceInfo? ParseHeartbeatInfo(string? info)
    {
        if (string.IsNullOrWhiteSpace(info)) return null;
        var f = info.Split(',');
        string? Text(int i) => f.Length > i && f[i].Trim().Length > 0 ? f[i].Trim() : null;
        int? Num(int i) => int.TryParse(Text(i), out var n) ? n : null;
        return new DeviceInfo(Text(0), Num(1), Num(2), Num(3), Text(4), Num(8));
    }

    /// <summary>Reads the same facts from an INFO command reply.</summary>
    public static DeviceInfo FromInfoReply(IReadOnlyDictionary<string, string> data)
    {
        int? Num(string key) => data.TryGetValue(key, out var v) && int.TryParse(v, out var n) ? n : null;
        return new DeviceInfo(data.GetValueOrDefault("FWVersion"), Num("UserCount"), Num("FPCount"), Num("TransactionCount"),
            data.GetValueOrDefault("IPAddress"), Num("FaceCount"));
    }

    /// <summary>ZKTeco encoding of a date and time for "SET OPTIONS DateTime=".</summary>
    public static long EncodeTime(DateTime t) =>
        ((long)(t.Year - 2000) * 12 * 31 + (t.Month - 1) * 31 + (t.Day - 1)) * 86400L + (t.Hour * 60 + t.Minute) * 60 + t.Second;

    /// <summary>Operations an Admin can start from the device page.</summary>
    public static readonly IReadOnlyList<DeviceOperation> Operations =
    [
        new("upload-new", "Upload new logs now", "The device sends every punch it has not sent yet.", false),
        new("upload-all", "Re-send all logs", "The device sends every punch still in its memory again. Bridge stores each punch once.", false),
        new("sync-clock", "Sync device clock", "Sets the device clock to the current time in the device's time zone.", false),
        new("info", "Read device info", "Model, firmware, IP address and counts.", true),
        new("reboot", "Reboot", "Restarts the device. It reconnects by itself.", false)
    ];

    /// <summary>Command text for an operation; <paramref name="deviceNow"/> is the current time in the device's time zone.</summary>
    public static string? CommandFor(string key, DateTime deviceNow) => key switch
    {
        "upload-new" => "CHECK",
        "upload-all" => "DATA QUERY ATTLOG StartTime=2000-01-01 00:00:00\tEndTime=2099-12-31 23:59:59",
        "sync-clock" => $"SET OPTIONS DateTime={EncodeTime(deviceNow)}",
        "info" => "INFO",
        "reboot" => "REBOOT",
        _ => null
    };

    /// <summary>Commands sent to devices that are still waiting for approval (they only read information).</summary>
    public static bool IsReadOnlyCommand(string command) => command.Equals("INFO", StringComparison.OrdinalIgnoreCase);

    // ---------- users and templates ----------

    /// <summary>ZKTeco privilege 14 = device administrator, 0 = normal user.</summary>
    public const int AdminPrivilege = 14;

    /// <summary>
    /// Parses users and templates from OPERLOG:
    ///   USER PIN=1001\tName=Ali\tPri=0\tPasswd=\tCard=123\tGrp=1
    ///   FP PIN=1001\tFID=6\tSize=512\tValid=1\tTMP=…
    ///   FACE PIN=1001\tFID=0\tSIZE=…\tVALID=1\tTMP=…
    ///   BIODATA Pin=1001\tNo=0\tIndex=0\tType=8\tTmp=…   (Type 1 finger, 2/9 face, 8 palm)
    /// </summary>
    public static OperLog ParseOperLog(string body)
    {
        var users = new List<ZkUser>();
        var templates = new List<ZkTemplate>();
        foreach (var raw in body.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            var space = line.IndexOf(' ');
            if (space <= 0) continue;
            var kind = line[..space].Trim().ToUpperInvariant();
            var f = Fields(line[(space + 1)..]);
            var pin = f.GetValueOrDefault("PIN");
            if (string.IsNullOrWhiteSpace(pin)) continue;
            switch (kind)
            {
                case "USER":
                    users.Add(new ZkUser(pin, Blank(f.GetValueOrDefault("Name")), Int(f.GetValueOrDefault("Pri")),
                        Blank(f.GetValueOrDefault("Passwd")), Blank(f.GetValueOrDefault("Card"))));
                    break;
                case "FP":
                    if (f.GetValueOrDefault("TMP") is { Length: > 0 } fp) templates.Add(new ZkTemplate(pin, "Finger", Int(f.GetValueOrDefault("FID")), fp));
                    break;
                case "FACE":
                    if (f.GetValueOrDefault("TMP") is { Length: > 0 } face) templates.Add(new ZkTemplate(pin, "Face", 0, face));
                    break;
                case "BIODATA":
                    if (f.GetValueOrDefault("Tmp") is { Length: > 0 } bio)
                    {
                        var type = Int(f.GetValueOrDefault("Type")) switch { 1 => "Finger", 2 or 9 => "Face", 8 => "Palm", _ => null };
                        if (type is not null) templates.Add(new ZkTemplate(pin, type, type == "Finger" ? Int(f.GetValueOrDefault("No")) : 0, bio));
                    }
                    break;
            }
        }
        return new OperLog(users, templates);
    }

    /// <summary>Command that creates or updates a user on the device.</summary>
    public static string UserCommand(ZkUser u) =>
        $"DATA UPDATE USERINFO PIN={Clean(u.Pin)}\tName={Clean(u.Name)}\tPri={u.Privilege}\tPasswd={Clean(u.Password)}\tCard={Clean(u.Card)}\tGrp=1\tTZ=0000000000000000";

    /// <summary>Command that writes a template to the device.</summary>
    public static string TemplateCommand(ZkTemplate t) => t.Type switch
    {
        "Finger" => $"DATA UPDATE FINGERTMP PIN={Clean(t.Pin)}\tFID={t.Index}\tSize={t.Template.Length}\tValid=1\tTMP={t.Template}",
        "Face" => $"DATA UPDATE FACE PIN={Clean(t.Pin)}\tFID=0\tSize={t.Template.Length}\tValid=1\tTMP={t.Template}",
        _ => $"DATA UPDATE BIODATA Pin={Clean(t.Pin)}\tNo=0\tIndex=0\tValid=1\tDuress=0\tType=8\tMajorVer=0\tMinorVer=0\tFormat=0\tTmp={t.Template}"
    };

    /// <summary>Command that removes a user (and the user's templates) from the device.</summary>
    public static string DeleteUserCommand(string pin) => $"DATA DELETE USERINFO PIN={Clean(pin)}";

    /// <summary>The "PIN=" value of a user command, or null for other commands.</summary>
    public static string? CommandPin(string command)
    {
        if (!command.StartsWith("DATA ", StringComparison.OrdinalIgnoreCase)) return null;
        var space = command.IndexOf("PIN=", StringComparison.OrdinalIgnoreCase);
        if (space < 0) return null;
        var rest = command[(space + 4)..];
        var tab = rest.IndexOf('\t');
        return tab < 0 ? rest.Trim() : rest[..tab].Trim();
    }

    private static Dictionary<string, string> Fields(string text) =>
        text.Split('\t').Select(p => p.Split('=', 2)).Where(p => p.Length == 2 && p[0].Trim().Length > 0)
            .GroupBy(p => p[0].Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First()[1].Trim(), StringComparer.OrdinalIgnoreCase);

    private static int Int(string? s) => int.TryParse(s, out var n) ? n : 0;
    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
    private static string Clean(string? s) => (s ?? "").Replace("\t", " ").Replace("\n", " ").Replace("\r", " ");
}
