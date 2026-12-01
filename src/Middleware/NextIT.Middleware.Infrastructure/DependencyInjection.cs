using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NextIT.Middleware.Core.Configuration;
using NextIT.Middleware.Infrastructure.Configuration;
using NextIT.Middleware.Infrastructure.Hosting;
using NextIT.Middleware.Infrastructure.Persistence;
using NextIT.Middleware.Infrastructure.Security;
using NextIT.Middleware.Infrastructure.Setup;
using Serilog;

namespace NextIT.Middleware.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Shared services for every middleware host (Web, Gateway, Worker): machine-local settings,
    /// encryption keys shared by all three services, the database context and setup services.
    /// </summary>
    public static IServiceCollection AddMiddlewareInfrastructure(this IServiceCollection services, string serviceName)
    {
        MiddlewarePaths.EnsureCreated();

        // One key ring for Web, Gateway and Worker, so each can read the encrypted database password.
        var dp = services.AddDataProtection()
            .SetApplicationName("NextIT.Middleware")
            .PersistKeysToFileSystem(new DirectoryInfo(MiddlewarePaths.KeysFolder));
        if (OperatingSystem.IsWindows()) dp.ProtectKeysWithDpapi(protectToLocalMachine: true);

        services.AddSingleton<IDatabaseSettingsStore>(sp =>
            new FileDatabaseSettingsStore(sp.GetRequiredService<IDataProtectionProvider>(), sp.GetRequiredService<IConfiguration>()));

        // The connection string is read when a context is created, so it works right after the Setup wizard saves it.
        services.AddDbContext<MiddlewareDbContext>((sp, o) =>
        {
            var cs = sp.GetRequiredService<IDatabaseSettingsStore>().GetConnectionString()
                     ?? throw new InvalidOperationException("The database is not configured yet. Run the Setup wizard.");
            o.UseSqlServer(cs, sql =>
            {
                sql.MigrationsHistoryTable("__EFMigrationsHistory", "mw");
                sql.EnableRetryOnFailure(3);
            });
        });

        services.AddSingleton<DatabaseSetupService>();
        services.AddSingleton<SetupState>();
        services.AddScoped<UserService>();
        services.AddScoped<AuditService>();

        services.AddHostedService(sp => new HeartbeatPublisher(
            serviceName,
            sp.GetRequiredService<IDatabaseSettingsStore>(),
            sp.GetRequiredService<DatabaseSetupService>(),
            sp.GetRequiredService<ILogger<HeartbeatPublisher>>()));

        return services;
    }

    /// <summary>
    /// Serilog: console + daily file in the machine-local logs folder (C:\ProgramData\NextIT\Middleware\logs).
    /// Levels can be tuned in appsettings.json → "Serilog".
    /// </summary>
    public static IServiceCollection AddMiddlewareLogging(this IServiceCollection services, IConfiguration configuration, string serviceName)
    {
        MiddlewarePaths.EnsureCreated();
        services.AddSerilog(lc => lc
            .ReadFrom.Configuration(configuration)
            .Enrich.WithProperty("Service", serviceName)
            .WriteTo.Console()
            .WriteTo.File(
                Path.Combine(MiddlewarePaths.LogsFolder, $"{serviceName.ToLowerInvariant()}-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 30,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}"));
        return services;
    }
}
