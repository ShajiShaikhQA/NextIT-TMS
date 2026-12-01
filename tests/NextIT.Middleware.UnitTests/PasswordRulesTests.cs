using NextIT.Middleware.Infrastructure.Security;
using Xunit;

namespace NextIT.Middleware.UnitTests;

public sealed class PasswordRulesTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("short1")]
    [InlineData("onlyletters")]
    [InlineData("12345678")]
    public void Weak_passwords_are_rejected(string? password) => Assert.NotNull(UserService.ValidatePassword(password));

    [Fact]
    public void Good_password_is_accepted() => Assert.Null(UserService.ValidatePassword("Admin2026x"));
}
