using Microsoft.EntityFrameworkCore;
using NextIT.Middleware.Core.Configuration;

namespace NextIT.Middleware.Infrastructure.Setup;

public enum SetupStage
{
    /// <summary>No database settings saved.</summary>
    NeedsDatabase,

    /// <summary>Settings saved but the database is missing, unreachable or not upgraded.</summary>
    NeedsDatabaseUpgrade,

    /// <summary>Database ready but no administrator account yet.</summary>
    NeedsAdmin,

    Complete
}

/// <summary>Cached answer to "is the application set up?", refreshed after each setup step.</summary>
public sealed class SetupState(IDatabaseSettingsStore store, DatabaseSetupService setup)
{
    private SetupStage? _stage;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public async Task<SetupStage> GetAsync(CancellationToken ct = default)
    {
        if (_stage is { } s) return s;
        await _lock.WaitAsync(ct);
        try
        {
            return _stage ??= await ComputeAsync(ct);
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Invalidate() => _stage = null;

    private async Task<SetupStage> ComputeAsync(CancellationToken ct)
    {
        if (!store.IsConfigured) return SetupStage.NeedsDatabase;
        if (!await setup.IsDatabaseReadyAsync(ct)) return SetupStage.NeedsDatabaseUpgrade;
        try
        {
            await using var db = DatabaseSetupService.CreateContext(store.GetConnectionString()!);
            return await db.AppUsers.AnyAsync(u => u.Role == Core.Entities.Roles.Admin && u.IsActive, ct)
                ? SetupStage.Complete
                : SetupStage.NeedsAdmin;
        }
        catch (Microsoft.Data.SqlClient.SqlException)
        {
            // Tables differ from the code (an old database): send the user to the wizard instead of crashing.
            return SetupStage.NeedsDatabaseUpgrade;
        }
    }
}
