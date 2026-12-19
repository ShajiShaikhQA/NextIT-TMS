using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Persistence;

namespace NextIT.Middleware.Infrastructure.Security;

/// <summary>Local accounts for the middleware admin (passwords hashed with the ASP.NET Core Identity hasher).</summary>
public sealed class UserService(MiddlewareDbContext db)
{
    private static readonly PasswordHasher<AppUser> Hasher = new();

    public const int MinPasswordLength = 8;

    public static string? ValidatePassword(string? password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength)
            return $"Password must be at least {MinPasswordLength} characters.";
        if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit))
            return "Password must contain letters and digits.";
        return null;
    }

    public async Task<AppUser> CreateAsync(string userName, string displayName, string password, string role, CancellationToken ct)
    {
        var user = new AppUser
        {
            UserName = userName.Trim(),
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? userName.Trim() : displayName.Trim(),
            Role = role,
            IsActive = true
        };
        user.PasswordHash = Hasher.HashPassword(user, password);
        db.AppUsers.Add(user);
        await db.SaveChangesAsync(ct);
        return user;
    }

    public static void SetPassword(AppUser user, string password) => user.PasswordHash = Hasher.HashPassword(user, password);

    /// <summary>Changes the password of an active account when the current password is right.</summary>
    public async Task<bool> ChangePasswordAsync(string userName, string current, string next, CancellationToken ct)
    {
        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.UserName == userName, ct);
        if (user is null || !user.IsActive || Hasher.VerifyHashedPassword(user, user.PasswordHash, current) == PasswordVerificationResult.Failed) return false;
        SetPassword(user, next);
        user.UpdatedUtc = DateTime.UtcNow;
        user.UpdatedBy = userName;
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>Returns the user when the name and password match an active account.</summary>
    public async Task<AppUser?> VerifyAsync(string userName, string password, CancellationToken ct)
    {
        var name = userName.Trim();
        var user = await db.AppUsers.FirstOrDefaultAsync(u => u.UserName == name, ct);
        if (user is null || !user.IsActive) return null;

        var result = Hasher.VerifyHashedPassword(user, user.PasswordHash, password);
        if (result == PasswordVerificationResult.Failed) return null;
        if (result == PasswordVerificationResult.SuccessRehashNeeded) user.PasswordHash = Hasher.HashPassword(user, password);

        user.LastLoginUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return user;
    }
}
