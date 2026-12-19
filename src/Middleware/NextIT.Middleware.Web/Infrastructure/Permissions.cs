using System.Security.Claims;
using NextIT.Middleware.Core.Entities;

namespace NextIT.Middleware.Web;

/// <summary>What the signed-in account may do (page-by-page privileges come later).</summary>
public static class Permissions
{
    /// <summary>Make changes to devices, users, enrollments and access control (Admin or Operator).</summary>
    public static bool CanManage(this ClaimsPrincipal user) => user.IsInRole(Roles.Admin) || user.IsInRole(Roles.Operator);

    /// <summary>Settings, operators, database, error resolution.</summary>
    public static bool IsAdmin(this ClaimsPrincipal user) => user.IsInRole(Roles.Admin);
}
