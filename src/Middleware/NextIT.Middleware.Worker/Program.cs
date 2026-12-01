using NextIT.Middleware.Infrastructure;

const string ServiceName = "Worker";

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(o => o.ServiceName = "NextIT Middleware Worker");

builder.Services.AddMiddlewareLogging(builder.Configuration, ServiceName);
builder.Services.AddMiddlewareInfrastructure(ServiceName);

// Jobs (normalizer, outbox dispatcher, device watchdog, reconciliation) are added from middleware-v0.3.0.

builder.Build().Run();
