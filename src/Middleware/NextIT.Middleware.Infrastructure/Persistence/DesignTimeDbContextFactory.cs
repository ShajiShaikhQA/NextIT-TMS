using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace NextIT.Middleware.Infrastructure.Persistence;

/// <summary>
/// Used only by EF Core tools (Add-Migration / dotnet ef). Creating a migration does not connect to
/// a database, so this placeholder connection string is never used to connect and holds no secret.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<MiddlewareDbContext>
{
    public MiddlewareDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<MiddlewareDbContext>()
            .UseSqlServer("Server=localhost;Database=NextIT_Middleware_Design;Integrated Security=true;TrustServerCertificate=true",
                sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "mw"))
            .Options;
        return new MiddlewareDbContext(options);
    }
}
