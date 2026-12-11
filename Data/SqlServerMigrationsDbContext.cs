using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CampusEvents.Data;

/// <summary>
/// Owns the SQL Server / Azure SQL migration history (Migrations/SqlServer). It has exactly the same model as
/// <see cref="ApplicationDbContext"/>; the web application itself always uses ApplicationDbContext. Only the
/// separately authorized migration operator uses this type, through the EF tools:
/// <c>dotnet ef database update --context SqlServerMigrationsDbContext</c>.
/// The SQLite history (Migrations/*.cs) stays attached to ApplicationDbContext for Development and tests.
/// </summary>
public sealed class SqlServerMigrationsDbContext(DbContextOptions<SqlServerMigrationsDbContext> options)
    : ApplicationDbContext(options);

/// <summary>
/// Design-time factory for the EF tools. The connection string comes only from the migration operator's own
/// environment (ConnectionStrings__DefaultConnection) and is never committed. Without it a placeholder is used,
/// which is enough for "migrations add" and "migrations script" (they do not connect).
/// </summary>
public sealed class SqlServerMigrationsDbContextFactory : IDesignTimeDbContextFactory<SqlServerMigrationsDbContext>
{
    private const string Placeholder = "Server=(placeholder);Database=cemsdb;Integrated Security=True;TrustServerCertificate=False";

    public SqlServerMigrationsDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            connectionString = Placeholder;
        }

        var options = new DbContextOptionsBuilder<SqlServerMigrationsDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        return new SqlServerMigrationsDbContext(options);
    }
}
