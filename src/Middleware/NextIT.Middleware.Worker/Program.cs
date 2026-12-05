using NextIT.Middleware.Infrastructure;

const string ServiceName = "Worker";

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(o => o.ServiceName = "NextIT Bridge Worker");

builder.Services.AddMiddlewareLogging(builder.Configuration, ServiceName);
builder.Services.AddMiddlewareInfrastructure(ServiceName);

// Attendance processing and the outbox to NextIT TMS come in v0.7.0.

builder.Build().Run();
