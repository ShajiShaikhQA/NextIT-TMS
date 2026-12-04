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

    /// <summary>Commands an Admin may send from the Devices page in v0.3.0.</summary>
    public static readonly IReadOnlyDictionary<string, string> AdminCommands = new Dictionary<string, string>
    {
        ["INFO"] = "Read device information",
        ["CHECK"] = "Ask the device to upload anything not sent yet",
        ["REBOOT"] = "Restart the device"
    };
}
