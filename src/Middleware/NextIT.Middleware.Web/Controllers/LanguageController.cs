using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using NextIT.Middleware.Web.Localization;

namespace NextIT.Middleware.Web.Controllers;

/// <summary>English / Arabic switch (header menu and sign-in page) and Settings → Languages.</summary>
public sealed class LanguageController : Controller
{
    /// <summary>Saves the chosen language in a cookie for a year and goes back to the page.</summary>
    [AllowAnonymous, HttpGet("language/{code}")]
    public IActionResult Set(string code, string? returnUrl)
    {
        var lang = code == Texts.Arabic ? Texts.Arabic : Texts.English;
        Response.Cookies.Append(
            Texts.CookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture("en-GB", lang)),
            new CookieOptions { Expires = DateTimeOffset.UtcNow.AddYears(1), IsEssential = true, HttpOnly = true, SameSite = SameSiteMode.Lax });
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : "/");
    }

    /// <summary>Where the text files are and which texts still need Arabic.</summary>
    [Authorize(Policy = "Admin"), HttpGet("configuration/languages")]
    public IActionResult Index()
    {
        var en = Texts.All(Texts.English);
        var ar = Texts.All(Texts.Arabic);
        var keys = en.Keys.Union(ar.Keys).OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
        var vm = new LanguagesViewModel
        {
            Folder = Texts.Folder,
            EnglishFile = Texts.FileOf(Texts.English),
            ArabicFile = Texts.FileOf(Texts.Arabic),
            EnglishExists = System.IO.File.Exists(Texts.FileOf(Texts.English)),
            ArabicExists = System.IO.File.Exists(Texts.FileOf(Texts.Arabic)),
            Rows = keys.Select(k => new LanguageRow(k, en.TryGetValue(k, out var e) ? e : k, ar.TryGetValue(k, out var a) ? a : "")).ToList()
        };
        return View(vm);
    }
}

public sealed class LanguagesViewModel
{
    public string Folder { get; init; } = "";
    public string EnglishFile { get; init; } = "";
    public string ArabicFile { get; init; } = "";
    public bool EnglishExists { get; init; }
    public bool ArabicExists { get; init; }
    public List<LanguageRow> Rows { get; init; } = [];
    public int Missing => Rows.Count(r => string.IsNullOrWhiteSpace(r.Arabic));
}

public sealed record LanguageRow(string Key, string English, string Arabic);
