using System.Net;
using System.Text.Json;

namespace NextIT.Middleware.Core.Configuration;

/// <summary>
/// Machine-local folder for Bridge settings, keys, logs and photos: C:\ProgramData\NextIT\Middleware on Windows.
/// Override with the NEXTIT_MIDDLEWARE_HOME environment variable.
/// </summary>
public static class BridgeHome
{
    public const string Variable = "NEXTIT_MIDDLEWARE_HOME";

    public static string Path
    {
        get
        {
            var overridden = Environment.GetEnvironmentVariable(Variable);
            if (!string.IsNullOrWhiteSpace(overridden)) return overridden;
            return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "NextIT", "Middleware");
        }
    }
}

/// <summary>
/// Address and port the Gateway listens on (devices connect here). Saved per PC in gateway.json by
/// NextIT Bridge Manager; read by the Gateway at start. Without the file the Gateway uses appsettings.json (port 7081).
/// </summary>
public sealed class GatewaySettings
{
    public const int DefaultPort = 7081;
    public const string AllAddresses = "0.0.0.0";

    /// <summary>"0.0.0.0" = all network adapters, or one IPv4 address of this PC.</summary>
    public string ListenAddress { get; set; } = AllAddresses;

    public int Port { get; set; } = DefaultPort;

    public DateTime? SavedUtc { get; set; }

    /// <summary>URL Kestrel binds to.</summary>
    public string ListenUrl => $"http://{ListenAddress}:{Port}";

    /// <summary>URL to check the Gateway from this PC.</summary>
    public string CheckUrl => ListenAddress == AllAddresses ? $"http://127.0.0.1:{Port}" : $"http://{ListenAddress}:{Port}";

    /// <summary>Returns a message when the values cannot be used, otherwise null.</summary>
    public string? Validate()
    {
        if (Port is < 1 or > 65535) return "The port must be between 1 and 65535.";
        if (ListenAddress != AllAddresses &&
            (!IPAddress.TryParse(ListenAddress, out var ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork))
            return "Choose all network adapters or one IPv4 address of this PC.";
        return null;
    }

    public static string FilePath(string home) => Path.Combine(home, "gateway.json");

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>The saved settings, or null when there is no (readable) file.</summary>
    public static GatewaySettings? Load(string home)
    {
        var path = FilePath(home);
        if (!File.Exists(path)) return null;
        try
        {
            var s = JsonSerializer.Deserialize<GatewaySettings>(File.ReadAllText(path));
            return s is not null && s.Validate() is null ? s : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Save(string home)
    {
        Directory.CreateDirectory(home);
        SavedUtc = DateTime.UtcNow;
        File.WriteAllText(FilePath(home), JsonSerializer.Serialize(this, Json));
    }
}
