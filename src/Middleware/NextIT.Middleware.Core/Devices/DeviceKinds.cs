namespace NextIT.Middleware.Core.Devices;

/// <summary>
/// The device type an Admin picks: In, Out, In/Out (attendance terminals by direction), Enroll (enrollment station:
/// users are enrolled there, its punches don't count as attendance) or Access Control (door controller).
/// Stored as Device.DeviceType ("Attendance" / "Enroll" / "Access") plus Device.Direction; for Access Control the
/// direction says which readers the doors have (In, Out, or both).
/// </summary>
public static class DeviceKinds
{
    public const string In = "In", Out = "Out", InOut = "InOut", Enroll = "Enroll", Access = "Access";

    public static readonly IReadOnlyList<(string Value, string Label)> All =
        [(In, "In"), (Out, "Out"), (InOut, "In/Out"), (Enroll, "Enroll"), (Access, "Access Control")];

    public static bool IsValid(string? kind) => All.Any(k => k.Value == kind);

    public static string Of(string? deviceType, string? direction) => deviceType switch
    {
        "Access" => Access,
        "Enroll" => Enroll,
        _ => direction is In or Out ? direction : InOut
    };

    public static string Label(string kind) => All.FirstOrDefault(k => k.Value == kind).Label ?? kind;

    public static string LabelOf(string? deviceType, string? direction) => Label(Of(deviceType, direction));

    /// <summary>Kind (+ reader direction for Access Control) → stored device type and direction.</summary>
    public static (string DeviceType, string Direction) Split(string kind, string? readers = null) => kind switch
    {
        Access => ("Access", readers is In or Out ? readers : InOut),
        Enroll => ("Enroll", InOut),
        In or Out => ("Attendance", kind),
        _ => ("Attendance", InOut)
    };
}
