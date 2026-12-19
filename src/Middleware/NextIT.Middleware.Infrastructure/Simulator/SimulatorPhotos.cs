namespace NextIT.Middleware.Infrastructure.Simulator;

/// <summary>
/// Photos the simulator gives to new users (and shows when they punch), read from a folder on the Bridge PC
/// (Settings → Simulator → Photo folder, SYS_Settings "Simulator.PhotoFolder"). The photos stay in that folder;
/// only the names are listed and single files are served.
/// </summary>
public static class SimulatorPhotos
{
    public const string FolderSetting = "Simulator.PhotoFolder";
    public const int MaxBytes = 10 * 1024 * 1024;

    private static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".png"] = "image/png",
        [".webp"] = "image/webp", [".gif"] = "image/gif", [".bmp"] = "image/bmp"
    };

    /// <summary>Image file names in the folder (not sub-folders), sorted. Empty when the folder is not set or missing.</summary>
    public static List<string> List(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return [];
        return Directory.EnumerateFiles(folder)
            .Where(f => Types.ContainsKey(Path.GetExtension(f)) && new FileInfo(f).Length is > 0 and <= MaxBytes)
            .Select(f => Path.GetFileName(f))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Full path and content type of one photo, or null. Only plain file names of images in the folder are accepted,
    /// so a request cannot reach other files ("..\", sub-folders, other types).
    /// </summary>
    public static (string Path, string ContentType)? Find(string? folder, string name)
    {
        if (string.IsNullOrWhiteSpace(folder) || string.IsNullOrWhiteSpace(name)) return null;
        if (name != System.IO.Path.GetFileName(name) || name.Contains("..")) return null;
        if (!Types.TryGetValue(System.IO.Path.GetExtension(name), out var type)) return null;
        var full = System.IO.Path.GetFullPath(System.IO.Path.Combine(folder, name));
        var root = System.IO.Path.GetFullPath(folder).TrimEnd(System.IO.Path.DirectorySeparatorChar) + System.IO.Path.DirectorySeparatorChar;
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(full)) return null;
        return new FileInfo(full).Length is > 0 and <= MaxBytes ? (full, type) : null;
    }

    /// <summary>Cleans a folder path typed in the settings page (quotes, spaces, trailing slash).</summary>
    public static string? Clean(string? folder)
    {
        var f = folder?.Trim().Trim('"').Trim();
        if (string.IsNullOrEmpty(f)) return null;
        return f.Length > 3 ? f.TrimEnd('\\', '/') : f;
    }
}
