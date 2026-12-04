using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NextIT.Middleware.Core.Configuration;
using NextIT.Middleware.Infrastructure.Persistence;

namespace NextIT.Middleware.Infrastructure.Setup;

public sealed record SetupResult(bool Success, string Message);

/// <summary>Database part of the Setup wizard: test a connection, create / upgrade the database.</summary>
public sealed class DatabaseSetupService(IDatabaseSettingsStore store, ILogger<DatabaseSetupService> log)
{
    /// <summary>Try to connect to the server (database "master", so a database that does not exist yet is fine).</summary>
    public async Task<SetupResult> TestAsync(DatabaseSettings settings, string? plainPassword, CancellationToken ct)
    {
        var cs = new SqlConnectionStringBuilder(store.BuildConnectionString(settings, plainPassword)) { InitialCatalog = "master" };
        try
        {
            await using var conn = new SqlConnection(cs.ConnectionString);
            await conn.OpenAsync(ct);
            await using var cmd = new SqlCommand(
                "SELECT CAST(SERVERPROPERTY('ProductVersion') AS nvarchar(40)), CAST(SERVERPROPERTY('Edition') AS nvarchar(120)), " +
                "CASE WHEN DB_ID(@db) IS NULL THEN 0 ELSE 1 END", conn);
            cmd.Parameters.AddWithValue("@db", settings.Database.Trim());
            await using var r = await cmd.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            var exists = r.GetInt32(2) == 1;
            return new SetupResult(true,
                $"Connected to SQL Server {r.GetString(0)} ({r.GetString(1)}). " +
                (exists ? $"Database '{settings.Database}' exists and will be upgraded." : $"Database '{settings.Database}' will be created."));
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Database connection test failed: server {Server}, database {Database}, {Authentication} authentication", settings.Server, settings.Database, settings.Authentication);
            return new SetupResult(false, ex.Message);
        }
    }

    /// <summary>Create the database if needed and apply all migrations.</summary>
    public async Task<SetupResult> CreateOrUpgradeAsync(CancellationToken ct)
    {
        var cs = store.GetConnectionString();
        if (cs is null) return new SetupResult(false, "Database settings are not saved yet.");
        try
        {
            await using var db = CreateContext(cs);
            var all = db.Database.GetMigrations().ToList();
            if (all.Count == 0)
            {
                log.LogError("Creating the database failed: the project has no migration yet (run Add-Migration InitialCreate)");
                return new SetupResult(false,
                    "The project has no database migration yet. From the repository folder run: " +
                    "scripts\\add-migration.cmd InitialCreate  — then try again.");
            }
            if (db.Database.HasPendingModelChanges())
            {
                log.LogError("Creating / upgrading the database failed: the code has database changes that no migration contains");
                return new SetupResult(false, ModelChangesMessage);
            }
            var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
            await db.Database.MigrateAsync(ct);
            log.LogInformation("Database ready: {Count} migration(s) applied", pending.Count);
            return new SetupResult(true, pending.Count == 0
                ? "Database is up to date."
                : $"Database ready ({pending.Count} migration(s) applied).");
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Creating / upgrading the database failed");
            return new SetupResult(false, ex.Message);
        }
    }

    public const string ModelChangesMessage =
        "The code has database changes that no migration contains (for example after a pull). From the repository folder run: " +
        "scripts\\add-migration.cmd <ShortName>  — then restart and prepare the database again.";

    /// <summary>True when the database can be reached, the migrations match the code, and none is pending.</summary>
    public async Task<bool> IsDatabaseReadyAsync(CancellationToken ct)
    {
        var cs = store.GetConnectionString();
        if (cs is null) return false;
        try
        {
            await using var db = CreateContext(cs);
            if (!await db.Database.CanConnectAsync(ct)) return false;
            if (!db.Database.GetMigrations().Any()) return false;
            if (db.Database.HasPendingModelChanges())
            {
                log.LogWarning("Database not ready: {Message}", ModelChangesMessage);
                return false;
            }
            return !(await db.Database.GetPendingMigrationsAsync(ct)).Any();
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Database readiness check failed");
            return false;
        }
    }

    public static MiddlewareDbContext CreateContext(string connectionString) =>
        new(new DbContextOptionsBuilder<MiddlewareDbContext>()
            .UseSqlServer(connectionString, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "mw"))
            .Options);
}
