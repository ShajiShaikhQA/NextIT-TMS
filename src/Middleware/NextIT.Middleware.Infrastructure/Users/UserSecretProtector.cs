using Microsoft.AspNetCore.DataProtection;

namespace NextIT.Middleware.Infrastructure.Users;

/// <summary>Encrypts device passwords (keypad PINs) of users. Web and Gateway share the same keys.</summary>
public sealed class UserSecretProtector(IDataProtectionProvider provider)
{
    private readonly IDataProtector _protector = provider.CreateProtector("NextIT.Bridge.UserPassword.v1");

    public string? Protect(string? plain) => string.IsNullOrEmpty(plain) ? null : _protector.Protect(plain);

    public string? Unprotect(string? protectedValue)
    {
        if (string.IsNullOrEmpty(protectedValue)) return null;
        try { return _protector.Unprotect(protectedValue); }
        catch (System.Security.Cryptography.CryptographicException) { return null; }
    }
}
