using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Persistence;

namespace NextIT.Middleware.Web.Infrastructure;

/// <summary>
/// Checks the signed-in account on every request: a deactivated or deleted account is signed out at once,
/// and a changed role or name takes effect without signing in again.
/// </summary>
public static class SignInCheck
{
    public static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        if (!int.TryParse(context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id)) return;
        var db = context.HttpContext.RequestServices.GetService<MiddlewareDbContext>();
        if (db is null) return;
        AppUser? user;
        try
        {
            user = await db.AppUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, context.HttpContext.RequestAborted);
        }
        catch (Exception)
        {
            // Database not reachable (setup / outage): keep the session; pages show their own errors.
            return;
        }
        if (user is null || !user.IsActive)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return;
        }
        if (context.Principal!.FindFirstValue(ClaimTypes.Role) != user.Role || context.Principal.FindFirstValue("display_name") != user.DisplayName
            || (context.Principal.FindFirstValue("display_name_ar") ?? "") != (user.DisplayNameAr ?? ""))
        {
            context.ReplacePrincipal(new ClaimsPrincipal(Identity(user)));
            context.ShouldRenew = true;
        }
    }

    public static ClaimsIdentity Identity(AppUser user) => new(
    [
        new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
        new Claim(ClaimTypes.Name, user.UserName),
        new Claim("display_name", user.DisplayName),
        new Claim("display_name_ar", user.DisplayNameAr ?? ""),
        new Claim(ClaimTypes.Role, user.Role)
    ], CookieAuthenticationDefaults.AuthenticationScheme);
}
