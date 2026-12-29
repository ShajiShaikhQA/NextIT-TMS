using Microsoft.EntityFrameworkCore;
using NextIT.Middleware.Infrastructure.Persistence;

namespace NextIT.Middleware.Web.Localization;

/// <summary>
/// Keeps the texts changed in Settings → Languages (table SYS_UiTexts) in memory: loads them at start, every two
/// minutes (changes made on another server), and straight after a save. Before setup the database may not exist yet;
/// then the shipped files are used.
/// </summary>
public sealed class UiTextLoader(IServiceScopeFactory scopes, ILogger<UiTextLoader> log) : BackgroundService
{
    public async Task ReloadAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MiddlewareDbContext>();
        var rows = await db.UiTexts.AsNoTracking().ToListAsync(ct);
        Texts.SetOverrides(rows.ToDictionary(r => r.Key, r => (r.English, r.Arabic), StringComparer.Ordinal));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var warned = false;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ReloadAsync(stoppingToken);
                warned = false;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // No database yet (setup) or the SYS_UiTexts table is not created yet: keep the file texts.
                if (!warned) log.LogInformation("Page texts from the database are not available yet ({Reason}); using Resources/i18n files.", ex.Message);
                warned = true;
            }
            try { await Task.Delay(TimeSpan.FromMinutes(warned ? 10 : 2), stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }
}
