namespace NextIT.Middleware.Core.Devices;

/// <summary>Readable names for ZKTeco punch states and verify modes.</summary>
public static class ZkCodes
{
    public static string PunchState(int code) => code switch
    {
        0 => "Check-in",
        1 => "Check-out",
        2 => "Break-out",
        3 => "Break-in",
        4 => "Overtime-in",
        5 => "Overtime-out",
        _ => $"State {code}"
    };

    public static string VerifyMode(int code) => code switch
    {
        0 => "Password",
        1 => "Fingerprint",
        2 => "Card",
        3 => "Password + fingerprint",
        4 => "Fingerprint + card",
        15 => "Face",
        25 => "Palm",
        _ => $"Mode {code}"
    };
}
