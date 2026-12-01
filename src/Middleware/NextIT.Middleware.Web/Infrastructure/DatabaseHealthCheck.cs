using Microsoft.Extensions.Diagnostics.HealthChecks;
using NextIT.Middleware.Infrastructure.Setup;

namespace NextIT.Middleware.Web.Infrastructure;

/// <summary>/health: is the database reachable and up to date?</summary>
public sealed class DatabaseHealthCheck(SetupState state, DatabaseSetupService setup) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        var stage = await state.GetAsync(ct);
        if (stage == SetupStage.NeedsDatabase) return HealthCheckResult.Degraded("Not set up yet (Setup wizard).");
        return await setup.IsDatabaseReadyAsync(ct)
            ? HealthCheckResult.Healthy("Database reachable and up to date.")
            : HealthCheckResult.Unhealthy("Database unreachable or needs an upgrade.");
    }
}
