using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Persistence;

namespace NextIT.Middleware.Infrastructure.Simulator;

/// <summary>Changes the simulator sends: records added or changed, and ids removed.</summary>
public sealed class SimSyncRequest
{
    public List<JsonElement> Upserts { get; set; } = [];
    public List<string> Deletes { get; set; } = [];
}

/// <summary>Everything the simulator loads when it starts.</summary>
public sealed record SimState(
    IReadOnlyList<JsonElement> Devices,
    IReadOnlyList<JsonElement> People,
    IReadOnlyList<JsonElement> Attempts,
    IReadOnlyDictionary<string, JsonElement> Settings);

/// <summary>
/// Reads and writes the simulator's data (SIM_ tables). The simulator sends only what changed;
/// each record is stored as the simulator's JSON plus a few columns copied out of it.
/// </summary>
public sealed class SimulatorStore(MiddlewareDbContext db, ILogger<SimulatorStore> log)
{
    public const string EnabledSetting = "Simulator.Enabled";
    public static readonly string[] Collections = ["devices", "people", "attempts"];
    public static readonly string[] SettingKeys = ["protocol", "access", "activity"];
    private const int MaxIdLength = 64;

    public async Task<SimState> LoadAsync(CancellationToken ct)
    {
        var devices = await db.SimDevices.AsNoTracking().OrderBy(x => x.Name).Select(x => x.Data).ToListAsync(ct);
        var people = await db.SimPeople.AsNoTracking().OrderBy(x => x.UserId).Select(x => x.Data).ToListAsync(ct);
        var attempts = await db.SimLogs.AsNoTracking().OrderByDescending(x => x.OccurredUtc).ThenByDescending(x => x.LogNo).Select(x => x.Data).ToListAsync(ct);
        var settings = await db.SimSettings.AsNoTracking().ToListAsync(ct);
        return new SimState(
            devices.Select(Parse).ToList(),
            people.Select(Parse).ToList(),
            attempts.Select(Parse).ToList(),
            settings.ToDictionary(x => x.Key, x => Parse(x.Data)));
    }

    /// <summary>Applies the changes to one collection. Returns (upserted, deleted), or null for an unknown collection.</summary>
    public async Task<(int Upserted, int Deleted)?> SyncAsync(string collection, SimSyncRequest req, CancellationToken ct)
    {
        var result = collection switch
        {
            "devices" => await SyncAsync(db.SimDevices, req, ApplyDevice, ct),
            "people" => await SyncAsync(db.SimPeople, req, ApplyPerson, ct),
            "attempts" => await SyncAsync(db.SimLogs, req, ApplyAttempt, ct),
            _ => ((int, int)?)null
        };
        if (result is { } r && (r.Item1 > 0 || r.Item2 > 0))
            log.LogDebug("Simulator {Collection}: {Upserted} saved, {Deleted} removed", collection, r.Item1, r.Item2);
        return result;
    }

    public async Task SaveSettingAsync(string key, JsonElement value, CancellationToken ct)
    {
        var row = await db.SimSettings.FirstOrDefaultAsync(x => x.Key == key, ct);
        if (row is null) db.SimSettings.Add(row = new SimSetting { Key = key });
        row.Data = value.GetRawText();
        row.UpdatedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Removes every simulator record (Bridge's own device tables are not touched).</summary>
    public async Task<int> ClearAsync(CancellationToken ct)
    {
        var n = await db.SimLogs.ExecuteDeleteAsync(ct);
        n += await db.SimPeople.ExecuteDeleteAsync(ct);
        n += await db.SimDevices.ExecuteDeleteAsync(ct);
        n += await db.SimSettings.ExecuteDeleteAsync(ct);
        return n;
    }

    public async Task<(int Devices, int People, int Attempts, DateTime? LastChangeUtc)> CountsAsync(CancellationToken ct)
    {
        var last = new[]
        {
            await db.SimDevices.MaxAsync(x => (DateTime?)x.UpdatedUtc, ct),
            await db.SimPeople.MaxAsync(x => (DateTime?)x.UpdatedUtc, ct),
            await db.SimLogs.MaxAsync(x => (DateTime?)x.UpdatedUtc, ct),
            await db.SimSettings.MaxAsync(x => (DateTime?)x.UpdatedUtc, ct)
        }.Max();
        return (await db.SimDevices.CountAsync(ct), await db.SimPeople.CountAsync(ct), await db.SimLogs.CountAsync(ct), last);
    }

    // ---------- generic sync ----------

    private async Task<(int, int)?> SyncAsync<T>(DbSet<T> set, SimSyncRequest req, Action<T, JsonElement> apply, CancellationToken ct)
        where T : class, ISimRecord, new()
    {
        var now = DateTime.UtcNow;
        var incoming = new Dictionary<string, JsonElement>();
        foreach (var el in req.Upserts)
        {
            if (el.ValueKind != JsonValueKind.Object || Str(el, "id") is not { Length: > 0 and <= MaxIdLength } id) continue;
            incoming[id] = el; // the last copy of an id wins
        }

        var ids = incoming.Keys.ToList();
        var existing = ids.Count == 0 ? [] : await set.Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        foreach (var (id, el) in incoming)
        {
            if (!existing.TryGetValue(id, out var row)) set.Add(row = new T { Id = id });
            row.Data = el.GetRawText();
            row.UpdatedUtc = now;
            apply(row, el);
        }
        await db.SaveChangesAsync(ct);

        var deletes = req.Deletes.Where(d => d.Length is > 0 and <= MaxIdLength && !incoming.ContainsKey(d)).Distinct().ToList();
        var deleted = deletes.Count == 0 ? 0 : await set.Where(x => deletes.Contains(x.Id)).ExecuteDeleteAsync(ct);
        return (incoming.Count, deleted);
    }

    private static void ApplyDevice(SimDevice d, JsonElement el)
    {
        d.SerialNumber = Cut(Str(el, "serialNumber"), 64) ?? "";
        d.Name = Cut(Str(el, "name"), 100) ?? "";
    }

    private static void ApplyPerson(SimPerson p, JsonElement el)
    {
        p.UserId = Cut(Str(el, "userId"), 32) ?? "";
        p.Name = Cut(Str(el, "name"), 100) ?? "";
        p.IsActive = !el.TryGetProperty("active", out var a) || a.ValueKind != JsonValueKind.False;
    }

    private static void ApplyAttempt(SimLogRecord r, JsonElement el)
    {
        r.DeviceId = Cut(Str(el, "deviceId"), 64) ?? "";
        r.UserId = Cut(Str(el, "userId"), 32);
        r.OccurredUtc = DateTime.TryParse(Str(el, "realTime"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t)
            ? t : DateTime.UtcNow;
        if (el.TryGetProperty("log", out var logEl) && logEl.ValueKind == JsonValueKind.Object)
        {
            r.LogNo = logEl.TryGetProperty("logId", out var n) && n.TryGetInt32(out var no) ? no : null;
            r.Sent = logEl.TryGetProperty("sent", out var s) && s.ValueKind == JsonValueKind.True;
        }
        else
        {
            r.LogNo = null;
            r.Sent = null;
        }
    }

    private static string? Str(JsonElement el, string name) =>
        el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string? Cut(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];

    private static JsonElement Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }
}
