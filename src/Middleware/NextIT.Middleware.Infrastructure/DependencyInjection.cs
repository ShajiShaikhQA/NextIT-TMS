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
using NextIT.Middleware.Infrastructure.Devices;
using NextIT.Middleware.Infrastructure.Logging;
using NextIT.Middleware.Infrastructure.Notifications;
using Serilog;
using Serilog.Events;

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
        services.AddScoped<NotificationService>();
        services.AddScoped<DeviceIngestService>();
        services.AddSingleton<NextIT.Middleware.Infrastructure.Users.UserSecretProtector>();
        services.AddScoped<NextIT.Middleware.Infrastructure.Users.UserEnrollmentService>();
        services.AddScoped<NextIT.Middleware.Infrastructure.Users.UserSyncService>();
        services.AddScoped<NextIT.Middleware.Infrastructure.Access.AccessRuleService>();
        services.AddScoped<NextIT.Middleware.Infrastructure.Access.AccessEventService>();
        services.AddScoped<NextIT.Middleware.Infrastructure.Access.UserAccessService>();
        services.AddScoped<NextIT.Middleware.Infrastructure.Simulator.SimulatorStore>();

        services.AddHostedService(sp => new HeartbeatPublisher(
            serviceName,
            sp.GetRequiredService<IDatabaseSettingsStore>(),
            sp.GetRequiredService<DatabaseSetupService>(),
            sp.GetRequiredService<ILogger<HeartbeatPublisher>>()));

        return services;
    }

    /// <summary>
    /// Logging for every service, in C:\ProgramData\NextIT\Middleware\logs\&lt;Service&gt;\:
    ///   error-YYYYMMDD.log  – Error and Fatal only
    ///   info-YYYYMMDD.log   – everything else (Information, Warning)
    /// plus the database tables mw.SYS_Logs and mw.SYS_ErrorLogs once the database is ready.
    /// Levels can be tuned in appsettings.json → "Serilog".
    /// </summary>
    public static IServiceCollection AddMiddlewareLogging(this IServiceCollection services, IConfiguration configuration, string serviceName)
    {
        MiddlewarePaths.EnsureCreated();
        var folder = Path.Combine(MiddlewarePaths.LogsFolder, serviceName);
        Directory.CreateDirectory(folder);
        const string template = "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}";

        var dbSink = new DbLogSink(serviceName);
        services.AddSingleton(dbSink);
        services.AddHostedService<DbLogWriter>();

        services.AddSerilog(lc => lc
            .ReadFrom.Configuration(configuration)
            .Enrich.FromLogContext()
            .Enrich.WithProperty("Service", serviceName)
            .Filter.ByExcluding(ClientDisconnects.IsNoise)
            .WriteTo.Console()
            .WriteTo.Logger(l => l
                .Filter.ByExcluding(e => e.Level >= LogEventLevel.Error)
                .WriteTo.File(Path.Combine(folder, "info-.log"), rollingInterval: RollingInterval.Day,
                    retainedFileCountLimit: 30, fileSizeLimitBytes: 50_000_000, rollOnFileSizeLimit: true, outputTemplate: template))
            .WriteTo.Logger(l => l
                .Filter.ByIncludingOnly(e => e.Level >= LogEventLevel.Error)
                .WriteTo.File(Path.Combine(folder, "error-.log"), rollingInterval: RollingInterval.Day,
                    retainedFileCountLimit: 90, outputTemplate: template))
            .WriteTo.Sink(dbSink));
        return services;
    }
}
