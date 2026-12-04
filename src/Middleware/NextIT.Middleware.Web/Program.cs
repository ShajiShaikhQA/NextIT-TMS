using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.AspNetCore.Authorization;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure;
using NextIT.Middleware.Web.Infrastructure;

const string ServiceName = "Web";

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddMiddlewareLogging(builder.Configuration, ServiceName);
builder.Services.AddMiddlewareInfrastructure(ServiceName);

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/account/login";
        o.LogoutPath = "/account/logout";
        o.AccessDeniedPath = "/account/denied";
        o.Cookie.Name = "NextIT.Middleware.Auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.SlidingExpiration = true;
        o.ExpireTimeSpan = TimeSpan.FromHours(8);
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy("Admin", p => p.RequireRole(Roles.Admin));

// Every page needs a signed-in user unless marked [AllowAnonymous].
builder.Services.AddControllersWithViews(o =>
{
    o.Filters.Add(new AuthorizeFilter(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build()));
    o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
});

builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");
builder.Services.AddHttpClient();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/home/error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

// Until setup is complete, every page goes to the Setup wizard (only from this machine).
app.UseMiddleware<SetupGateMiddleware>();

app.UseAuthentication();
app.UseAuthorization();

// Adds the signed-in user to every log entry (files, SYS_Logs, SYS_ErrorLogs).
app.Use(async (ctx, next) =>
{
    using (Serilog.Context.LogContext.PushProperty("UserName", ctx.User.Identity?.IsAuthenticated == true ? ctx.User.Identity.Name : null))
        await next(ctx);
});

app.MapHealthChecks("/health").AllowAnonymous();
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");

app.Run();
