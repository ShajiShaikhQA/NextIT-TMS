namespace NextIT.Middleware.Core.Configuration;

public enum SqlAuthentication
{
    /// <summary>Windows / integrated security: the account the service runs as.</summary>
    Windows = 0,

    /// <summary>SQL Server login with user name and password.</summary>
    SqlServer = 1
}

/// <summary>
/// Database connection entered in the Setup wizard / Configuration UI.
/// Stored on the machine (never in source control); the password is encrypted.
/// </summary>
public sealed class DatabaseSettings
{
    public string Server { get; set; } = @"localhost\SQLEXPRESS";
    public string Database { get; set; } = "NextIT_Middleware";
    public SqlAuthentication Authentication { get; set; } = SqlAuthentication.Windows;
    public string? UserName { get; set; }

    /// <summary>Password, encrypted with ASP.NET Core Data Protection. Never the plain text.</summary>
    public string? PasswordProtected { get; set; }

    public bool Encrypt { get; set; } = true;
    public bool TrustServerCertificate { get; set; } = true;
    public int ConnectTimeoutSeconds { get; set; } = 15;
    public DateTime SavedUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>Reads and writes the machine-local database settings.</summary>
public interface IDatabaseSettingsStore
{
    /// <summary>True when database settings exist (file or environment override).</summary>
    bool IsConfigured { get; }

    DatabaseSettings? Load();

    /// <summary>Save settings; a non-empty <paramref name="plainPassword"/> replaces the stored password.</summary>
    void Save(DatabaseSettings settings, string? plainPassword);

    /// <summary>Connection string for EF Core / SqlClient, or null when not configured.</summary>
    string? GetConnectionString();

    /// <summary>Build a connection string from settings without saving (used by "Test connection").</summary>
    string BuildConnectionString(DatabaseSettings settings, string? plainPassword);
}
