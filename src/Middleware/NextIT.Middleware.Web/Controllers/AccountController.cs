using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NextIT.Middleware.Infrastructure.Security;
using NextIT.Middleware.Web.Models;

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
            ModelState.AddModelError("", "Wrong user name or password.");
            form.Password = "";
            return View(form);
        }

        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.UserName),
            new Claim("display_name", user.DisplayName),
            new Claim(ClaimTypes.Role, user.Role)
        ], CookieAuthenticationDefaults.AuthenticationScheme);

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

    [AllowAnonymous, HttpGet("denied")]
    public IActionResult Denied() => View();
}
