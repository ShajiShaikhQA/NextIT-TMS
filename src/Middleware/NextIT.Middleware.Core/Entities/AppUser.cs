namespace NextIT.Middleware.Core.Entities;

public static class Roles
{
    public const string Admin = "Admin";
    public const string Operator = "Operator";
    public static readonly string[] All = [Admin, Operator];
}

/// <summary>A person who signs in to the middleware admin (local account, no Azure AD).</summary>
public class AppUser
{
    public int Id { get; set; }
    public string UserName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Role { get; set; } = Roles.Operator;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginUtc { get; set; }
}
