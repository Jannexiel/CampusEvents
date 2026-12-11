using CampusEvents.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CampusEvents.Tests;

/// <summary>
/// Runs a test only when CEMS_TEST_SQLSERVER names a disposable SQL Server instance (a connection to master,
/// for example LocalDB on the CI runner or a local Developer instance). Never point it at Azure SQL or any
/// database with valuable records.
/// </summary>
public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(IsolatedSqlServerDatabase.MasterConnectionString))
        {
            Skip = "Set CEMS_TEST_SQLSERVER to a disposable SQL Server instance to run the SQL Server provider tests.";
        }
    }
}

/// <summary>
/// Creates a GUID-named database on the disposable instance, applies the committed SQL Server migrations
/// (SqlServerMigrationsDbContext, the same history the Azure database receives) and drops it afterwards.
/// </summary>
public sealed class IsolatedSqlServerDatabase : IAsyncDisposable
{
    public static string? MasterConnectionString => Environment.GetEnvironmentVariable("CEMS_TEST_SQLSERVER");

    private readonly string _databaseName;

    private IsolatedSqlServerDatabase(string databaseName)
    {
        _databaseName = databaseName;
        ConnectionString = new SqlConnectionStringBuilder(MasterConnectionString)
        {
            InitialCatalog = databaseName,
            Pooling = false
        }.ToString();
    }

    public string ConnectionString { get; }

    public static async Task<IsolatedSqlServerDatabase> CreateAsync()
    {
        var database = new IsolatedSqlServerDatabase($"cems_test_{Guid.NewGuid():N}");

        var options = new DbContextOptionsBuilder<SqlServerMigrationsDbContext>()
            .UseSqlServer(database.ConnectionString)
            .Options;
        await using var migrations = new SqlServerMigrationsDbContext(options);
        await migrations.Database.MigrateAsync();

        return database;
    }

    public SqlServerMigrationsDbContext CreateMigrationsContext() =>
        new(new DbContextOptionsBuilder<SqlServerMigrationsDbContext>().UseSqlServer(ConnectionString).Options);

    public ApplicationDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(ConnectionString).Options);

    public async ValueTask DisposeAsync()
    {
        SqlConnection.ClearAllPools();
        await using var master = new SqlConnection(MasterConnectionString);
        await master.OpenAsync();
        await using var command = master.CreateCommand();
        command.CommandText =
            $"IF DB_ID(N'{_databaseName}') IS NOT NULL BEGIN " +
            $"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
            $"DROP DATABASE [{_databaseName}]; END";
        await command.ExecuteNonQueryAsync();
    }
}
