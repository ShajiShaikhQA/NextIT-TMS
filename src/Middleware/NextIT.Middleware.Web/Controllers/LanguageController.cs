using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Persistence;
using NextIT.Middleware.Infrastructure.Security;
using NextIT.Middleware.Web.Localization;

using static NextIT.Middleware.Web.Localization.Texts;

namespace NextIT.Middleware.Web.Controllers;

/// <summary>English / Arabic switch (header menu and sign-in page) and Settings → Languages (page texts in both languages).</summary>
public sealed class LanguageController(MiddlewareDbContext db, AuditService audit, UiTextLoader loader) : Controller
{
    private string Me => User.Identity!.Name!;
    private string? Ip() => HttpContext.Connection.RemoteIpAddress?.ToString();

    /// <summary>Saves the chosen language in a cookie for a year and goes back to the page.</summary>
    [AllowAnonymous, HttpGet("language/{code}")]
    public IActionResult Set(string code, string? returnUrl)
    {
        var lang = code == Arabic ? Arabic : English;
        Response.Cookies.Append(
            CookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture("en-GB", lang)),
            new CookieOptions { Expires = DateTimeOffset.UtcNow.AddYears(1), IsEssential = true, HttpOnly = true, SameSite = SameSiteMode.Lax });
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : "/");
    }

    /// <summary>Every page text with its English and Arabic wording; changes are saved in SYS_UiTexts.</summary>
    [Authorize(Policy = "Admin"), HttpGet("configuration/languages")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var en = All(English);
        var ar = All(Arabic);
        Dictionary<string, UiText> saved;
        var tableReady = true;
        try { saved = await db.UiTexts.AsNoTracking().ToDictionaryAsync(x => x.Key, StringComparer.Ordinal, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            saved = [];
            tableReady = false;
        }

        var keys = en.Keys.Union(ar.Keys).Union(saved.Keys).OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
        var vm = new LanguagesViewModel
        {
            EnglishFile = FileOf(English),
            ArabicFile = FileOf(Arabic),
            TableReady = tableReady,
            Rows = keys.Select(k =>
            {
                saved.TryGetValue(k, out var s);
                return new LanguageRow(k,
                    en.TryGetValue(k, out var e) ? e : k,
                    ar.TryGetValue(k, out var a) ? a : "",
                    s?.English, s?.Arabic, s?.UpdatedBy, s?.UpdatedUtc);
            }).ToList()
        };
        return View(vm);
    }

    /// <summary>
    /// Saves the changed rows. key / en / ar come in the same order; an empty English and Arabic removes the row
    /// (the shipped text is used again).
    /// </summary>
    [Authorize(Policy = "Admin"), HttpPost("configuration/languages")]
    public async Task<IActionResult> Save(string[] key, string?[] en, string?[] ar, CancellationToken ct)
    {
        if (key.Length == 0 || en.Length != key.Length || ar.Length != key.Length)
        {
            TempData["Info"] = T("Nothing was changed.");
            return RedirectToAction(nameof(Index));
        }

        var existing = await db.UiTexts.Where(x => key.Contains(x.Key)).ToDictionaryAsync(x => x.Key, StringComparer.Ordinal, ct);
        int changed = 0, reset = 0;
        for (var i = 0; i < key.Length; i++)
        {
            var k = key[i];
            if (string.IsNullOrEmpty(k) || k.Length > 450) continue;
            var e = Clean(en[i]);
            var a = Clean(ar[i]);
            existing.TryGetValue(k, out var row);
            if (e is null && a is null)
            {
                if (row is not null) { db.UiTexts.Remove(row); reset++; }
                continue;
            }
            if (row is null)
            {
                row = new UiText { Key = k };
                db.UiTexts.Add(row);
            }
            row.English = e;
            row.Arabic = a;
            row.UpdatedBy = Me;
            row.UpdatedUtc = DateTime.UtcNow;
            changed++;
        }
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(Me, "Page texts changed", "SYS_UiTexts", $"{changed} saved, {reset} reset to the shipped text", Ip(), ct);
        await loader.ReloadAsync(ct);
        TempData["Info"] = T("{0} text(s) saved, {1} set back to the shipped text. Every page uses them now.", changed, reset);
        return RedirectToAction(nameof(Index));
    }

    private static string? Clean(string? s)
    {
        s = s?.Trim();
        return string.IsNullOrEmpty(s) ? null : s.Length > 1000 ? s[..1000] : s;
    }
}

public sealed class LanguagesViewModel
{
    public string EnglishFile { get; init; } = "";
    public string ArabicFile { get; init; } = "";

    /// <summary>False until the BilingualNames migration has created SYS_UiTexts.</summary>
    public bool TableReady { get; init; }

    public List<LanguageRow> Rows { get; init; } = [];
    public int Missing => Rows.Count(r => string.IsNullOrWhiteSpace(r.SavedArabic) && string.IsNullOrWhiteSpace(r.FileArabic));
    public int Changed => Rows.Count(r => r.SavedEnglish is not null || r.SavedArabic is not null);
}

/// <param name="Key">The English text the code looks up.</param>
/// <param name="FileEnglish">Wording from en.json.</param>
/// <param name="FileArabic">Text from ar.json.</param>
/// <param name="SavedEnglish">Changed in this page (SYS_UiTexts), or null.</param>
/// <param name="SavedArabic">Changed in this page (SYS_UiTexts), or null.</param>
public sealed record LanguageRow(string Key, string FileEnglish, string FileArabic, string? SavedEnglish, string? SavedArabic, string? UpdatedBy, DateTime? UpdatedUtc);
