using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using NextIT.Middleware.Core.Configuration;

namespace NextIT.Middleware.Infrastructure.Configuration;

/// <summary>
/// Stores <see cref="DatabaseSettings"/> in a JSON file on the machine (see <see cref="MiddlewarePaths"/>).
/// The password is encrypted with Data Protection. An explicit connection string in configuration
/// (ConnectionStrings:Middleware, e.g. from an environment variable on a build server) takes precedence.
/// </summary>
public sealed class FileDatabaseSettingsStore : IDatabaseSettingsStore
{
    private const string Purpose = "NextIT.Middleware.DatabasePassword.v1";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly IDataProtector _protector;
    private readonly IConfiguration _configuration;
    private readonly string _file;
    private readonly object _gate = new();
    private DatabaseSettings? _cached;
    private DateTime _cachedStamp;

    public FileDatabaseSettingsStore(IDataProtectionProvider protection, IConfiguration configuration, string? file = null)
    {
        _protector = protection.CreateProtector(Purpose);
        _configuration = configuration;
        _file = file ?? MiddlewarePaths.DatabaseSettingsFile;
    }

    private string? OverrideConnectionString => _configuration.GetConnectionString("Middleware");

    public bool IsConfigured => !string.IsNullOrWhiteSpace(OverrideConnectionString) || File.Exists(_file);

    public DatabaseSettings? Load()
    {
        lock (_gate)
        {
            if (!File.Exists(_file)) return _cached = null;
            var stamp = File.GetLastWriteTimeUtc(_file);
            if (_cached is not null && stamp == _cachedStamp) return _cached;
            _cached = JsonSerializer.Deserialize<DatabaseSettings>(File.ReadAllText(_file), Json);
            _cachedStamp = stamp;
            return _cached;
        }
    }

    public void Save(DatabaseSettings settings, string? plainPassword)
    {
        lock (_gate)
        {
            if (settings.Authentication == SqlAuthentication.Windows)
            {
                settings.UserName = null;
                settings.PasswordProtected = null;
            }
            else if (!string.IsNullOrEmpty(plainPassword))
            {
                settings.PasswordProtected = _protector.Protect(plainPassword);
            }
            else
            {
                // Keep the existing password when the form leaves it empty.
                settings.PasswordProtected ??= Load()?.PasswordProtected;
            }

            settings.SavedUtc = DateTime.UtcNow;
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            var tmp = _file + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(settings, Json));
            File.Move(tmp, _file, overwrite: true);
            _cached = null;
        }
    }

    public string? GetConnectionString()
    {
        if (!string.IsNullOrWhiteSpace(OverrideConnectionString)) return OverrideConnectionString;
        var s = Load();
        return s is null ? null : BuildConnectionString(s, null);
    }

    public string BuildConnectionString(DatabaseSettings s, string? plainPassword)
    {
        var b = new SqlConnectionStringBuilder
        {
            DataSource = s.Server.Trim(),
            InitialCatalog = s.Database.Trim(),
            Encrypt = s.Encrypt,
            TrustServerCertificate = s.TrustServerCertificate,
            ConnectTimeout = Math.Clamp(s.ConnectTimeoutSeconds, 5, 120),
            ApplicationName = "NextIT.Middleware",
            MultipleActiveResultSets = false
        };

        if (s.Authentication == SqlAuthentication.Windows)
        {
            b.IntegratedSecurity = true;
        }
        else
        {
            b.IntegratedSecurity = false;
            b.UserID = s.UserName ?? "";
            b.Password = !string.IsNullOrEmpty(plainPassword)
                ? plainPassword
                : s.PasswordProtected is null ? "" : _protector.Unprotect(s.PasswordProtected);
        }

        return b.ConnectionString;
    }
}
