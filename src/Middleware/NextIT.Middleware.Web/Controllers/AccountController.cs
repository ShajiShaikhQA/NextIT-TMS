using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NextIT.Middleware.Infrastructure.Security;
using NextIT.Middleware.Web.Models;

using static NextIT.Middleware.Web.Localization.Texts;

namespace NextIT.Middleware.Web.Controllers;

[Route("account")]
public sealed class AccountController(UserService users, AuditService audit) : Controller
{
    [AllowAnonymous, HttpGet("login")]
    public IActionResult Login(string? returnUrl) => View(new LoginForm { ReturnUrl = returnUrl });

    [AllowAnonymous, HttpPost("login")]
    public async Task<IActionResult> Login(LoginForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(form);

        var user = await users.VerifyAsync(form.UserName, form.Password, ct);
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        if (user is null)
        {
            await audit.WriteAsync(form.UserName, "Sign-in failed", ip: ip, ct: ct);
            ModelState.AddModelError("", T("Wrong user name or password."));
            form.Password = "";
            return View(form);
        }

        var identity = NextIT.Middleware.Web.Infrastructure.SignInCheck.Identity(user);

        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = form.RememberMe });
        await audit.WriteAsync(user.UserName, "Signed in", ip: ip, ct: ct);

        return Url.IsLocalUrl(form.ReturnUrl) ? Redirect(form.ReturnUrl!) : Redirect("/");
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        await audit.WriteAsync(User.Identity?.Name ?? "", "Signed out", ip: HttpContext.Connection.RemoteIpAddress?.ToString(), ct: ct);
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Redirect("/account/login");
    }

    // ---------- my password ----------

    [HttpGet("password")]
    public IActionResult Password() => View(new ChangePasswordForm());

    [HttpPost("password")]
    public async Task<IActionResult> Password(ChangePasswordForm form, CancellationToken ct)
    {
        if (form.NewPassword != form.ConfirmPassword) ModelState.AddModelError(nameof(form.ConfirmPassword), T("The two new passwords are not the same."));
        if (UserService.ValidatePassword(form.NewPassword) is { } rule) ModelState.AddModelError(nameof(form.NewPassword), T(rule));
        if (!ModelState.IsValid) return View(form);
        if (!await users.ChangePasswordAsync(User.Identity!.Name!, form.CurrentPassword, form.NewPassword, ct))
        {
            ModelState.AddModelError(nameof(form.CurrentPassword), T("The current password is wrong."));
            return View(new ChangePasswordForm());
        }
        await audit.WriteAsync(User.Identity!.Name!, "Password changed", ip: HttpContext.Connection.RemoteIpAddress?.ToString(), ct: ct);
        TempData["Info"] = T("Your password is changed.");
        return Redirect("/");
    }

    [AllowAnonymous, HttpGet("denied")]
    public IActionResult Denied() => View();
}
