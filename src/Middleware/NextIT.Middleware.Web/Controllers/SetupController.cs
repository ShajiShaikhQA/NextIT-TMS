using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NextIT.Middleware.Core.Configuration;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Security;
using NextIT.Middleware.Infrastructure.Setup;
using NextIT.Middleware.Web.Models;

using static NextIT.Middleware.Web.Localization.Texts;

namespace NextIT.Middleware.Web.Controllers;

/// <summary>
/// First-run wizard: 1) database connection (Windows or SQL authentication), 2) create / upgrade the database,
/// 3) first administrator. Only reachable from the server itself while setup is incomplete (see SetupGateMiddleware).
/// </summary>
[AllowAnonymous]
[Route("setup")]
public sealed class SetupController(
    IDatabaseSettingsStore store,
    DatabaseSetupService setup,
    SetupState state,
    IServiceProvider services,
    ILogger<SetupController> log) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var stage = await state.GetAsync(ct);
        return View(new SetupViewModel { Stage = stage, Database = DatabaseForm.From(store.Load()) });
    }

    /// <summary>"Test connection" button (AJAX).</summary>
    [HttpPost("test")]
    public async Task<IActionResult> Test([Bind(Prefix = "Database")] DatabaseForm form, CancellationToken ct)
    {
        var existing = store.Load();
        form.HasStoredPassword = existing?.PasswordProtected is not null;
        var errors = form.Validate().ToList();
        if (errors.Count > 0) return Json(new { ok = false, message = string.Join(" ", errors.Select(e => T(e.Error))) });
        var r = await setup.TestAsync(form.ToSettings(existing), form.Password, ct);
        return Json(new { ok = r.Success, message = r.Message });
    }

    /// <summary>Save the connection, then create or upgrade the database.</summary>
    [HttpPost("database")]
    public async Task<IActionResult> Database([Bind(Prefix = "Database")] DatabaseForm form, CancellationToken ct)
    {
        var existing = store.Load();
        form.HasStoredPassword = existing?.PasswordProtected is not null;
        foreach (var (field, error) in form.Validate()) ModelState.AddModelError($"Database.{field}", T(error));
        if (!ModelState.IsValid) return View("Index", new SetupViewModel { Stage = await state.GetAsync(ct), Database = form });

        var settings = form.ToSettings(existing);
        var test = await setup.TestAsync(settings, form.Password, ct);
        if (!test.Success)
            return View("Index", new SetupViewModel { Stage = await state.GetAsync(ct), Database = form, Message = test.Message, MessageIsError = true });

        store.Save(settings, form.Password);
        log.LogInformation("Database settings saved: {Server} / {Database} ({Auth})", settings.Server, settings.Database, settings.Authentication);

        var result = await setup.CreateOrUpgradeAsync(ct);
        state.Invalidate();
        return View("Index", new SetupViewModel
        {
            Stage = await state.GetAsync(ct),
            Database = DatabaseForm.From(store.Load()),
            Message = result.Message,
            MessageIsError = !result.Success
        });
    }

    /// <summary>Create the first administrator.</summary>
    [HttpPost("admin")]
    public async Task<IActionResult> Admin([Bind(Prefix = "Admin")] AdminForm form, CancellationToken ct)
    {
        var stage = await state.GetAsync(ct);
        if (stage != SetupStage.NeedsAdmin) return RedirectToAction(nameof(Index));

        var pwError = UserService.ValidatePassword(form.Password);
        if (pwError is not null) ModelState.AddModelError("Admin.Password", T(pwError));
        if (!ModelState.IsValid)
            return View("Index", new SetupViewModel { Stage = stage, Database = DatabaseForm.From(store.Load()), Admin = form });

        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserService>();
        var audit = scope.ServiceProvider.GetRequiredService<AuditService>();
        await users.CreateAsync(form.UserName, form.DisplayName, form.Password, Roles.Admin, ct);
        await audit.WriteAsync(form.UserName, "Setup completed", "Administrator created", ip: HttpContext.Connection.RemoteIpAddress?.ToString(), ct: ct);
        state.Invalidate();

        TempData["Info"] = T("Setup is complete. Sign in with the administrator account.");
        return Redirect("/account/login");
    }
}
