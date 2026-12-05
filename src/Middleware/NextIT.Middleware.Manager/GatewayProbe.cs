using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.ServiceProcess;
using System.Text.Json;

namespace NextIT.Middleware.Manager;

/// <summary>What the Manager found out about the Gateway.</summary>
internal sealed record GatewayStatus(bool Running, bool PortInUse, bool OtherProgram, string? Setup, bool? DatabaseReady, string? Error);

/// <summary>Checks the Gateway over HTTP, the port, the network adapters and the Windows service.</summary>
internal static class GatewayProbe
{
    /// <summary>Name of the Windows service when the Gateway is installed as one.</summary>
    public const string ServiceName = "NextITBridgeGateway";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(2) };

    public static async Task<GatewayStatus> CheckAsync(string checkUrl, int port)
    {
        var inUse = IsPortInUse(port);
        try
        {
            using var r = await Http.GetAsync($"{checkUrl}/health");
            var text = await r.Content.ReadAsStringAsync();
            using var json = JsonDocument.Parse(text);
            var root = json.RootElement;
            if (root.TryGetProperty("service", out var svc) && svc.GetString() == "Gateway")
            {
                return new GatewayStatus(true, inUse, false,
                    root.TryGetProperty("setup", out var setup) ? setup.GetString() : null,
                    root.TryGetProperty("database", out var db) && db.ValueKind is JsonValueKind.True or JsonValueKind.False ? db.GetBoolean() : null,
                    null);
            }
            return new GatewayStatus(false, inUse, true, null, null, null);
        }
        catch (JsonException)
        {
            // Something answered, but not the Gateway.
            return new GatewayStatus(false, inUse, true, null, null, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return new GatewayStatus(false, inUse, inUse, null, null, ex.Message);
        }
    }

    public static bool IsPortInUse(int port) =>
        IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(e => e.Port == port);

    /// <summary>IPv4 addresses of this PC's active network adapters (no loopback).</summary>
    public static List<(string Address, string Adapter)> LocalAddresses() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses
                .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                .Select(a => (a.Address.ToString(), n.Name)))
            .Distinct()
            .ToList();

    /// <summary>The Gateway's Windows service, or null when it is not installed (running from Visual Studio or a console).</summary>
    public static ServiceController? Service()
    {
        try
        {
            return ServiceController.GetServices().FirstOrDefault(s => s.ServiceName.Equals(ServiceName, StringComparison.OrdinalIgnoreCase));
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
