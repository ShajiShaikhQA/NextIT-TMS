using NextIT.Middleware.Core.Entities;

using static NextIT.Middleware.Web.Localization.Texts;

namespace NextIT.Middleware.Web.Localization;

/// <summary>
/// Names typed in by users in English and Arabic (stored side by side, e.g. Name / NameAr): the one for the page
/// language. When no Arabic was entered the English one is shown.
/// </summary>
public static class Names
{
    public static string Shown(this Device d) => Pick(d.Name, d.NameAr);
    public static string? ShownLocation(this Device d) => d.Location is null && d.LocationAr is null ? null : Pick(d.Location, d.LocationAr);
    public static string Shown(this BridgeUser u) => Pick(u.Name, u.NameAr);
    public static string? ShownDepartment(this BridgeUser u) => u.Department is null && u.DepartmentAr is null ? null : Pick(u.Department, u.DepartmentAr);
    public static string Shown(this AccessDoor d) => Pick(d.Name, d.NameAr);
    public static string Shown(this AccessGroup g) => Pick(g.Name, g.NameAr);
    public static string Shown(this AccessTimeZone z) => Pick(z.Name, z.NameAr);
    public static string Shown(this AccessHoliday h) => Pick(h.Name, h.NameAr);
    public static string Shown(this AppUser u) => Pick(u.DisplayName, u.DisplayNameAr);
}
