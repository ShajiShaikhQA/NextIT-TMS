using System.Net;
using System.Net.Sockets;

namespace NextIT.Middleware.Infrastructure.Devices;

public sealed record ScanHit(string IpAddress, int Port);

/// <summary>
/// Finds devices on the local network by trying a TCP connection to known device ports on every address
/// in a range. Only runs when an Admin starts it, on the range the Admin enters.
/// </summary>
public static class NetworkScanner
{
    public const int MaxAddresses = 1024;

    /// <summary>Ports device brands listen on: ZKTeco 4370, web / ISAPI 80 and 443, Hikvision SDK 8000.</summary>
    public static readonly int[] DefaultPorts = [4370, 80, 8000];

    public static bool TryParseRange(string? from, string? to, out uint first, out uint last, out string? error)
    {
        first = last = 0;
        error = null;
        if (!TryIpv4(from, out first)) { error = "Enter a valid start address, e.g. 192.168.1.1."; return false; }
        if (string.IsNullOrWhiteSpace(to)) last = first;
        else if (!TryIpv4(to, out last)) { error = "Enter a valid end address, e.g. 192.168.1.254."; return false; }
        if (last < first) { error = "The end address must come after the start address."; return false; }
        if (last - first + 1 > MaxAddresses) { error = $"Scan at most {MaxAddresses} addresses at a time."; return false; }
        return true;
    }

    public static bool TryIpv4(string? text, out uint value)
    {
        value = 0;
        if (!IPAddress.TryParse(text?.Trim(), out var ip) || ip.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = ip.GetAddressBytes();
        value = (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]);
        return true;
    }

    public static string ToText(uint v) => $"{v >> 24}.{(v >> 16) & 255}.{(v >> 8) & 255}.{v & 255}";

    public static bool InRange(string? ip, uint first, uint last) => TryIpv4(ip, out var v) && v >= first && v <= last;

    public static async Task<List<ScanHit>> ScanAsync(uint first, uint last, IReadOnlyCollection<int> ports, TimeSpan timeout, CancellationToken ct)
    {
        var targets = new List<(string Ip, int Port)>();
        for (var a = first; a <= last && a >= first; a++)
            foreach (var port in ports) targets.Add((ToText(a), port));

        var hits = new List<ScanHit>();
        using var gate = new SemaphoreSlim(64);
        await Task.WhenAll(targets.Select(async t =>
        {
            await gate.WaitAsync(ct);
            try
            {
                using var client = new TcpClient();
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(timeout);
                await client.ConnectAsync(t.Ip, t.Port, cts.Token);
                lock (hits) hits.Add(new ScanHit(t.Ip, t.Port));
            }
            catch (Exception ex) when (ex is SocketException or OperationCanceledException)
            {
                // nothing listening
            }
            finally
            {
                gate.Release();
            }
        }));
        ct.ThrowIfCancellationRequested();
        return hits.OrderBy(h => TryIpv4(h.IpAddress, out var v) ? v : 0).ThenBy(h => h.Port).ToList();
    }
}
