using NextIT.Middleware.Core.Configuration;
using NextIT.Middleware.Gateway.Endpoints;
using NextIT.Middleware.Infrastructure;
using NextIT.Middleware.Infrastructure.Devices;
using NextIT.Middleware.Infrastructure.Setup;

const string ServiceName = "Gateway";

var builder = WebApplication.CreateBuilder(args);

// Address and port saved with NextIT Bridge Manager (gateway.json) win over appsettings.json.
if (GatewaySettings.Load(BridgeHome.Path) is { } gateway)
    builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Kestrel:Endpoints:Http:Url"] = gateway.ListenUrl });
builder.Host.UseWindowsService(o => o.ServiceName = "NextIT Bridge Gateway");

builder.Services.AddMiddlewareLogging(builder.Configuration, ServiceName);
builder.Services.AddMiddlewareInfrastructure(ServiceName);
builder.Services.AddSingleton<GatewayReadiness>();

// The Gateway owns device connection state: it marks silent devices offline and times out unanswered commands.
builder.Services.AddHostedService<DeviceWatchdog>();

// The simulator saves people with photos in one request.
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 100 * 1024 * 1024);

// The simulator runs in a browser on another origin, so device endpoints allow cross-origin calls.
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();
app.UseCors();

app.MapGet("/", () => Results.Text("NextIT Bridge – Gateway. Devices connect here (ZKTeco ADMS: /iclock/*)."));

app.MapGet("/health", async (SetupState state, DatabaseSetupService setup, CancellationToken ct) =>
{
    var stage = await state.GetAsync(ct);
    var db = await setup.IsDatabaseReadyAsync(ct);
    return Results.Json(new { service = ServiceName, status = db ? "Healthy" : "Degraded", setup = stage.ToString(), database = db });
});

app.MapZkPush();
app.MapSimulatorApi();

app.Run();
