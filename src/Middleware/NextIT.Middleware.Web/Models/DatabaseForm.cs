using System.ComponentModel.DataAnnotations;
using NextIT.Middleware.Core.Configuration;

namespace NextIT.Middleware.Web.Models;

/// <summary>Database connection form used by the Setup wizard and Configuration → Database.</summary>
public sealed class DatabaseForm
{
    [Required, Display(Name = "SQL Server")]
    public string Server { get; set; } = @"localhost\SQLEXPRESS";

    [Required, Display(Name = "Database name")]
    [RegularExpression(@"^[A-Za-z0-9_\-]{1,100}$", ErrorMessage = "Letters, digits, _ and - only.")]
    public string Database { get; set; } = "NextIT_Middleware";

    public SqlAuthentication Authentication { get; set; } = SqlAuthentication.Windows;

    [Display(Name = "SQL login")]
    public string? UserName { get; set; }

    [DataType(DataType.Password)]
    public string? Password { get; set; }

    [Display(Name = "Encrypt connection")]
    public bool Encrypt { get; set; } = true;

    [Display(Name = "Trust server certificate")]
    public bool TrustServerCertificate { get; set; } = true;

    [Range(5, 120), Display(Name = "Timeout (seconds)")]
    public int ConnectTimeoutSeconds { get; set; } = 15;

    /// <summary>A password is already stored (shown as "unchanged" in the form).</summary>
    public bool HasStoredPassword { get; set; }

    public static DatabaseForm From(DatabaseSettings? s) => s is null
        ? new DatabaseForm()
        : new DatabaseForm
        {
            Server = s.Server,
            Database = s.Database,
            Authentication = s.Authentication,
            UserName = s.UserName,
            Encrypt = s.Encrypt,
            TrustServerCertificate = s.TrustServerCertificate,
            ConnectTimeoutSeconds = s.ConnectTimeoutSeconds,
            HasStoredPassword = !string.IsNullOrEmpty(s.PasswordProtected)
        };

    public DatabaseSettings ToSettings(DatabaseSettings? existing) => new()
    {
        Server = Server.Trim(),
        Database = Database.Trim(),
        Authentication = Authentication,
        UserName = Authentication == SqlAuthentication.SqlServer ? UserName?.Trim() : null,
        PasswordProtected = Authentication == SqlAuthentication.SqlServer ? existing?.PasswordProtected : null,
        Encrypt = Encrypt,
        TrustServerCertificate = TrustServerCertificate,
        ConnectTimeoutSeconds = ConnectTimeoutSeconds
    };

    /// <summary>Extra checks that depend on the authentication type.</summary>
    public IEnumerable<(string Field, string Error)> Validate()
    {
        if (Authentication == SqlAuthentication.SqlServer)
        {
            if (string.IsNullOrWhiteSpace(UserName)) yield return (nameof(UserName), "Enter the SQL login.");
            if (string.IsNullOrEmpty(Password) && !HasStoredPassword) yield return (nameof(Password), "Enter the password.");
        }
    }
}

public sealed class AdminForm
{
    [Required, StringLength(64, MinimumLength = 3), Display(Name = "User name")]
    [RegularExpression(@"^[A-Za-z0-9_.\-@]+$", ErrorMessage = "Letters, digits and . _ - @ only.")]
    public string UserName { get; set; } = "admin";

    [Required, StringLength(100), Display(Name = "Display name")]
    public string DisplayName { get; set; } = "Administrator";

    [Required, DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Required, DataType(DataType.Password), Display(Name = "Confirm password"), Compare(nameof(Password), ErrorMessage = "Passwords do not match.")]
    public string ConfirmPassword { get; set; } = "";
}

public sealed class LoginForm
{
    [Required, Display(Name = "User name")]
    public string UserName { get; set; } = "";

    [Required, DataType(DataType.Password)]
    public string Password { get; set; } = "";

    public bool RememberMe { get; set; }
    public string? ReturnUrl { get; set; }
}

public sealed class SetupViewModel
{
    public NextIT.Middleware.Infrastructure.Setup.SetupStage Stage { get; set; }
    public DatabaseForm Database { get; set; } = new();
    public AdminForm Admin { get; set; } = new();
    public string? Message { get; set; }
    public bool MessageIsError { get; set; }
}

public sealed record ServiceStatus(string Name, string Machine, string Version, DateTime? LastSeenUtc, bool Alive);

public sealed class DashboardViewModel
{
    public string Server { get; set; } = "";
    public string Database { get; set; } = "";
    public string Authentication { get; set; } = "";
    public int Devices { get; set; }
    public int DevicesOnline { get; set; }
    public int DevicesPending { get; set; }
    public int PunchesToday { get; set; }
    public int Users { get; set; }
    public int PendingEnrollments { get; set; }
    public int PendingOutbox { get; set; }
    public int OpenErrors { get; set; }
    public List<ServiceStatus> Services { get; set; } = [];
    public string GatewayUrl { get; set; } = "";
}
