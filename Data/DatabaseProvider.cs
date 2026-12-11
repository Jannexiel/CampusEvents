using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Data;

/// <summary>
/// Selects the EF Core provider from configuration. "Sqlite" (the default) is used for local Development and the
/// automated tests; "SqlServer" is used by the deployed application on Azure SQL (Database__Provider=SqlServer).
/// </summary>
public static class DatabaseProvider
{
    public const string Sqlite = "Sqlite";
    public const string SqlServer = "SqlServer";

    public static string Resolve(IConfiguration configuration)
    {
        var value = configuration["Database:Provider"];
        if (string.IsNullOrWhiteSpace(value) || string.Equals(value, Sqlite, StringComparison.OrdinalIgnoreCase))
        {
            return Sqlite;
        }

        if (string.Equals(value, SqlServer, StringComparison.OrdinalIgnoreCase))
        {
            return SqlServer;
        }

        throw new InvalidOperationException($"Database:Provider must be '{Sqlite}' or '{SqlServer}'.");
    }

    public static void Configure(DbContextOptionsBuilder options, string provider, string connectionString)
    {
        if (provider == SqlServer)
        {
            options.UseSqlServer(connectionString);
        }
        else
        {
            options.UseSqlite(connectionString);
        }
    }
}
