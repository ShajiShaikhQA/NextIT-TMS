using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NextIT.Middleware.Core.Configuration;
using NextIT.Middleware.Infrastructure.Security;
using NextIT.Middleware.Infrastructure.Setup;
using NextIT.Middleware.Web.Models;

using static NextIT.Middleware.Web.Localization.Texts;

namespace NextIT.Middleware.Web.Controllers;

/// <summary>Configuration UI (admins only). v0.1.0: the database connection. More sections follow.</summary>
[Authorize(Policy = "Admin")]
[Route("configuration")]
public sealed class ConfigurationController(
    IDatabaseSettingsStore store,
    DatabaseSetupService setup,
    SetupState state,
    AuditService audit) : Controller
{
    [HttpGet("database")]
    public IActionResult Database() => View(DatabaseForm.From(store.Load()));

    [HttpPost("database/test")]
    public async Task<IActionResult> Test(DatabaseForm form, CancellationToken ct)
    {
        var existing = store.Load();
        form.HasStoredPassword = existing?.PasswordProtected is not null;
        var errors = form.Validate().ToList();
        if (errors.Count > 0) return Json(new { ok = false, message = string.Join(" ", errors.Select(e => T(e.Error))) });
        var r = await setup.TestAsync(form.ToSettings(existing), form.Password, ct);
        return Json(new { ok = r.Success, message = r.Message });
    }

    [HttpPost("database")]
    public async Task<IActionResult> Database(DatabaseForm form, CancellationToken ct)
    {
        var existing = store.Load();
        form.HasStoredPassword = existing?.PasswordProtected is not null;
        foreach (var (field, error) in form.Validate()) ModelState.AddModelError(field, T(error));
        if (!ModelState.IsValid) return View(form);

        var settings = form.ToSettings(existing);
        var test = await setup.TestAsync(settings, form.Password, ct);
        if (!test.Success)
        {
            ViewBag.Error = T("Not saved — connection failed:") + " " + T(test.Message);
            return View(form);
        }

        // Write the audit entry in the current database before switching.
        await audit.WriteAsync(User.Identity!.Name!, "Database settings changed", $"{settings.Server}/{settings.Database}",
            settings.Authentication.ToString(), HttpContext.Connection.RemoteIpAddress?.ToString(), ct);

        store.Save(settings, form.Password);
        var result = await setup.CreateOrUpgradeAsync(ct);
        state.Invalidate();

        TempData[result.Success ? "Info" : "Error"] = result.Success
            ? "Database settings saved. " + result.Message + " Restart the Gateway and Worker services to use the new database."
            : "Saved, but the database could not be prepared: " + result.Message;
        return RedirectToAction(nameof(Database));
    }
}
