using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Area.Infrastructure;

/// <summary>
/// Lets "dotnet ef migrations add" work without starting the API. The connection string only
/// matters for "dotnet ef database update"; writing a migration never touches the server.
/// </summary>
public sealed class AreaDbFactory : IDesignTimeDbContextFactory<AreaDb>
{
    public AreaDb CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Database")
            ?? "Host=localhost;Port=5432;Database=area;Username=area;Password=***";

        return new AreaDb(new DbContextOptionsBuilder<AreaDb>().UseNpgsql(connectionString).Options);
    }
}
