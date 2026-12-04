using NextIT.Middleware.Infrastructure;
using NextIT.Middleware.Infrastructure.Devices;

const string ServiceName = "Worker";

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(o => o.ServiceName = "NextIT Bridge Worker");

builder.Services.AddMiddlewareLogging(builder.Configuration, ServiceName);
builder.Services.AddMiddlewareInfrastructure(ServiceName);

// Device watchdog: marks silent devices offline and notifies; times out unanswered commands.
builder.Services.AddHostedService<DeviceWatchdog>();

// Attendance processing and the outbox to NextIT TMS come in v0.7.0.

builder.Build().Run();
