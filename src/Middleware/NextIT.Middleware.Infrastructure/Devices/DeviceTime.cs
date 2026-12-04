namespace NextIT.Middleware.Infrastructure.Devices;

/// <summary>Turns device clock times into UTC using the device's IANA time zone (e.g. Asia/Qatar).</summary>
public static class DeviceTime
{
    public static TimeZoneInfo Zone(string? timeZoneId) =>
        !string.IsNullOrWhiteSpace(timeZoneId) && TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var tz) ? tz : TimeZoneInfo.Utc;

    public static bool IsKnown(string? timeZoneId) =>
        !string.IsNullOrWhiteSpace(timeZoneId) && TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out _);

    public static DateTime ToUtc(DateTime deviceLocal, string? timeZoneId)
    {
        var tz = Zone(timeZoneId);
        var unspecified = DateTime.SpecifyKind(deviceLocal, DateTimeKind.Unspecified);
        // A time skipped by a daylight-saving change cannot be converted; treat it as standard time.
        if (tz.IsInvalidTime(unspecified)) return DateTime.SpecifyKind(unspecified - tz.BaseUtcOffset, DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeToUtc(unspecified, tz);
    }

    /// <summary>Whole-hour UTC offset for the ZKTeco handshake "TimeZone=" option.</summary>
    public static int OffsetHours(string? timeZoneId) => (int)Math.Round(Zone(timeZoneId).GetUtcOffset(DateTime.UtcNow).TotalHours);

    /// <summary>Common zones offered on the device form. Any IANA name is accepted.</summary>
    public static readonly string[] Common =
    [
        "Asia/Qatar", "Asia/Riyadh", "Asia/Dubai", "Asia/Kuwait", "Asia/Bahrain", "Asia/Muscat",
        "Asia/Karachi", "Asia/Kolkata", "Asia/Manila", "Africa/Cairo", "Europe/London", "UTC"
    ];
}
