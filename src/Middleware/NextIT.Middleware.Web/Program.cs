using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.AspNetCore.Authorization;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure;
using NextIT.Middleware.Web.Infrastructure;
using NextIT.Middleware.Web.Localization;
using Microsoft.AspNetCore.Localization;
using System.Globalization;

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
        // A deactivated, deleted or re-roled account is signed out on its next request.
        o.Events.OnValidatePrincipal = SignInCheck.ValidateAsync;
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy("Admin", p => p.RequireRole(Roles.Admin))
    // Operators sign in and make changes (devices, users, enrollments, access control); settings stay with Admins.
    .AddPolicy("Manage", p => p.RequireRole(Roles.Admin, Roles.Operator));

// Every page needs a signed-in user unless marked [AllowAnonymous].
builder.Services.AddControllersWithViews(o =>
{
    o.Filters.Add(new AuthorizeFilter(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build()));
    o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    // Validation messages in English or Arabic (Resources/i18n/*.json).
    o.ModelMetadataDetailsProviders.Add(new DefaultValidationMessages());
    var m = o.ModelBindingMessageProvider;
    m.SetValueMustNotBeNullAccessor(v => Texts.T("A value is required."));
    m.SetMissingBindRequiredValueAccessor(v => Texts.T("A value is required."));
    m.SetAttemptedValueIsInvalidAccessor((v, f) => Texts.T("The value \"{0}\" is not valid.", v));
    m.SetUnknownValueIsInvalidAccessor(f => Texts.T("The value is not valid."));
    m.SetValueIsInvalidAccessor(v => Texts.T("The value \"{0}\" is not valid.", v));
    m.SetValueMustBeANumberAccessor(f => Texts.T("Enter a number."));
})
.AddDataAnnotationsLocalization(o => o.DataAnnotationLocalizerProvider = (_, _) => TextsLocalizer.Instance);
builder.Services.AddSingleton<Microsoft.Extensions.Localization.IStringLocalizerFactory>(TextsLocalizer.Instance);
builder.Services.AddSingleton<UiTextLoader>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<UiTextLoader>());

builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");
builder.Services.AddHttpClient();

// English / Arabic: texts in Resources/i18n/*.json (see Localization/Texts.cs). The language is kept in a cookie;
// dates and numbers keep the English format in both languages.
Texts.Configure(builder.Environment.ContentRootPath);
builder.Services.Configure<RequestLocalizationOptions>(o =>
{
    var format = new CultureInfo("en-GB");
    o.DefaultRequestCulture = new RequestCulture(format, new CultureInfo(Texts.English));
    o.SupportedCultures = [format];
    o.SupportedUICultures = [new CultureInfo(Texts.English), new CultureInfo(Texts.Arabic)];
    o.RequestCultureProviders = [new CookieRequestCultureProvider { CookieName = Texts.CookieName }];
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/home/error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRequestLocalization();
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
