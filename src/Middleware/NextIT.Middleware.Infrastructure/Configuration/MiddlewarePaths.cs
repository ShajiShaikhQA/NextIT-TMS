namespace NextIT.Middleware.Infrastructure.Configuration;

/// <summary>
/// Machine-local folder for settings, encryption keys and logs, outside the source tree:
/// Windows: C:\ProgramData\NextIT\Middleware. Override with the NEXTIT_MIDDLEWARE_HOME environment variable.
/// </summary>
public static class MiddlewarePaths
{
    public const string HomeVariable = "NEXTIT_MIDDLEWARE_HOME";

    public static string Home
    {
        get
        {
            var overridden = Environment.GetEnvironmentVariable(HomeVariable);
            if (!string.IsNullOrWhiteSpace(overridden)) return overridden;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "NextIT", "Middleware");
        }
    }

    public static string DatabaseSettingsFile => Path.Combine(Home, "database.json");
    public static string KeysFolder => Path.Combine(Home, "keys");
    public static string LogsFolder => Path.Combine(Home, "logs");
    /// <summary>Punch photos sent by devices: photos\&lt;serial&gt;\&lt;yyyy-MM&gt;\file.jpg.</summary>
    public static string PhotosFolder => Path.Combine(Home, "photos");

    public static void EnsureCreated()
    {
        Directory.CreateDirectory(Home);
        Directory.CreateDirectory(KeysFolder);
        Directory.CreateDirectory(LogsFolder);
        Directory.CreateDirectory(PhotosFolder);
    }
}
