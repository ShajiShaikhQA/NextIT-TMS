namespace NextIT.Middleware.Core.Entities;

public static class Roles
{
    public const string Admin = "Admin";
    public const string Operator = "Operator";
    public static readonly string[] All = [Admin, Operator];
}

/// <summary>
/// A person who signs in to NextIT Bridge (local account, no Azure AD) – the "security user", like SecurityUsers in ASIS Agent.
/// Admin: everything, including settings and operators. Operator: signs in and makes changes (devices, users, enrollments,
/// access control). Page-by-page privileges (view / add / edit / delete) come later. Table SYS_AppUsers.
/// </summary>
public class AppUser
{
    public int Id { get; set; }
    public string UserName { get; set; } = "";

    /// <summary>Full name.</summary>
    public string DisplayName { get; set; } = "";
    /// <summary>Full name in Arabic, shown when the page is in Arabic.</summary>
    public string? DisplayNameAr { get; set; }

    public string PasswordHash { get; set; } = "";
    public string Role { get; set; } = Roles.Operator;
    public bool IsActive { get; set; } = true;
    public string? Email { get; set; }
    public string? Phone { get; set; }

    /// <summary>Qatar ID (or other national ID).</summary>
    public string? Qid { get; set; }

    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedUtc { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime? LastLoginUtc { get; set; }
}
