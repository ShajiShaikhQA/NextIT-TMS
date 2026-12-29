using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using NextIT.Middleware.Infrastructure.Devices;

namespace NextIT.Middleware.Web.Models;

/// <summary>A simulated device as the simulator stored it in SIM_Devices.</summary>
public sealed record SimulatedDeviceRow(
    string SimId, string SerialNumber, string Name, string? Location, string? Model, string? Firmware, string? IpAddress,
    string Protocol, string Type, string Direction, string TimeZone, long? BridgeDeviceId)
{
    public static SimulatedDeviceRow From(string simId, string json, IReadOnlyDictionary<string, long> bridgeIdsBySerial)
    {
        using var doc = JsonDocument.Parse(json);
        var e = doc.RootElement;
        string? S(string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        var serial = S("serialNumber") ?? "";
        return new SimulatedDeviceRow(simId, serial, S("name") ?? serial, S("location"), S("model"), S("firmware"), S("ipAddress"),
            S("protocol") ?? "Push", S("type") ?? "Attendance", S("direction") ?? "InOut", S("timeZone") ?? "Asia/Qatar",
            bridgeIdsBySerial.TryGetValue(serial, out var id) ? id : null);
    }
}

public sealed record ScanResultRow(string IpAddress, int Port, string What, long? BridgeDeviceId, string? SimSerial);

public sealed class DiscoveryViewModel
{
    public bool SimulatorEnabled { get; set; }
    public List<SimulatedDeviceRow> Simulated { get; set; } = [];
    public string? From { get; set; }
    public string? To { get; set; }
    public string Ports { get; set; } = string.Join(", ", NetworkScanner.DefaultPorts);
    public bool Scanned { get; set; }
    public string? ScanError { get; set; }
    public List<ScanResultRow> Results { get; set; } = [];
    public double ScanSeconds { get; set; }
    public ManualDeviceForm Manual { get; set; } = new();
    public List<string> LocalAddresses { get; set; } = [];
}

/// <summary>Add a device by hand (a device that cannot push, or one found by a scan).</summary>
public sealed class ManualDeviceForm
{
    [Required, StringLength(64)]
    public string SerialNumber { get; set; } = "";

    [StringLength(100)]
    public string? Name { get; set; }

    [StringLength(100)]
    public string? NameAr { get; set; }

    [Required]
    public string Vendor { get; set; } = "ZKTeco";

    [StringLength(60)]
    public string? Model { get; set; }

    [Required, StringLength(45)]
    public string IpAddress { get; set; } = "";

    [Range(1, 65535)]
    public int Port { get; set; } = 4370;

    [Required]
    public string Protocol { get; set; } = "Pull";

    [StringLength(120)]
    public string? Location { get; set; }

    /// <summary>In, Out, InOut, Enroll or Access (device type).</summary>
    public string Kind { get; set; } = "InOut";

    /// <summary>Readers of an Access Control device.</summary>
    public string Direction { get; set; } = "InOut";

    public string TimeZone { get; set; } = "Asia/Qatar";
}
