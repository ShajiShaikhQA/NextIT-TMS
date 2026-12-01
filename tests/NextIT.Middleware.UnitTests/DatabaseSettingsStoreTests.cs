using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using NextIT.Middleware.Core.Configuration;
using NextIT.Middleware.Infrastructure.Configuration;
using Xunit;

namespace NextIT.Middleware.UnitTests;

public sealed class DatabaseSettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "nextit-tests-" + Guid.NewGuid().ToString("N"));
    private readonly IDataProtectionProvider _dp;

    public DatabaseSettingsStoreTests()
    {
        Directory.CreateDirectory(_dir);
        _dp = DataProtectionProvider.Create(new DirectoryInfo(Path.Combine(_dir, "keys")));
    }

    private FileDatabaseSettingsStore Store(IConfiguration? config = null) =>
        new(_dp, config ?? new ConfigurationBuilder().Build(), Path.Combine(_dir, "database.json"));

    [Fact]
    public void Not_configured_until_saved()
    {
        var store = Store();
        Assert.False(store.IsConfigured);
        Assert.Null(store.GetConnectionString());
    }

    [Fact]
    public void Windows_authentication_builds_integrated_security()
    {
        var store = Store();
        store.Save(new DatabaseSettings { Server = @"localhost\SQLEXPRESS", Database = "NextIT_Middleware", Authentication = SqlAuthentication.Windows }, null);

        var b = new SqlConnectionStringBuilder(store.GetConnectionString());
        Assert.True(b.IntegratedSecurity);
        Assert.Equal(@"localhost\SQLEXPRESS", b.DataSource);
        Assert.Equal("NextIT_Middleware", b.InitialCatalog);
        Assert.Equal("", b.Password);
    }

    [Fact]
    public void Sql_password_is_encrypted_on_disk_and_restored_in_connection_string()
    {
        var store = Store();
        store.Save(new DatabaseSettings { Server = "db1", Database = "X", Authentication = SqlAuthentication.SqlServer, UserName = "sa" }, "S3cret!Pass");

        var file = File.ReadAllText(Path.Combine(_dir, "database.json"));
        Assert.DoesNotContain("S3cret!Pass", file);

        var b = new SqlConnectionStringBuilder(store.GetConnectionString());
        Assert.False(b.IntegratedSecurity);
        Assert.Equal("sa", b.UserID);
        Assert.Equal("S3cret!Pass", b.Password);
    }

    [Fact]
    public void Empty_password_keeps_the_stored_one()
    {
        var store = Store();
        store.Save(new DatabaseSettings { Server = "db1", Database = "X", Authentication = SqlAuthentication.SqlServer, UserName = "sa" }, "First1Pass");
        var loaded = store.Load()!;
        store.Save(new DatabaseSettings { Server = "db2", Database = "X", Authentication = SqlAuthentication.SqlServer, UserName = "sa", PasswordProtected = loaded.PasswordProtected }, null);

        var b = new SqlConnectionStringBuilder(store.GetConnectionString());
        Assert.Equal("db2", b.DataSource);
        Assert.Equal("First1Pass", b.Password);
    }

    [Fact]
    public void Connection_string_from_configuration_wins()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Middleware"] = "Server=ci;Database=ci;Integrated Security=true" })
            .Build();
        var store = Store(config);
        Assert.True(store.IsConfigured);
        Assert.Contains("Server=ci", store.GetConnectionString());
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { /* temp folder */ }
    }
}
