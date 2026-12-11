using CampusEvents.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Tests;

/// <summary>
/// Creates a uniquely named SQLite database file, applies the committed CEMS migrations,
/// and deletes the file when the test finishes. CEMS uses SQLite in this project, so this
/// replaces the lesson's SQL Server LocalDB fixture with the same isolation contract.
/// </summary>
public sealed class IsolatedSqliteDatabase : IAsyncDisposable
{
    private readonly string _path;

    private IsolatedSqliteDatabase(string path)
    {
        _path = path;
        ConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Pooling = false
        }.ToString();
    }

    public string ConnectionString { get; }

    public static async Task<IsolatedSqliteDatabase> CreateAsync()
    {
        var path = Path.Combine(Path.GetTempPath(), $"cems-test-{Guid.NewGuid():N}.db");
        var database = new IsolatedSqliteDatabase(path);

        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();

        return database;
    }

    public ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(ConnectionString)
            .Options;

        return new ApplicationDbContext(options);
    }

    public ValueTask DisposeAsync()
    {
        SqliteConnection.ClearAllPools();

        foreach (var file in new[] { _path, _path + "-wal", _path + "-shm" })
        {
            try
            {
                if (File.Exists(file))
                {
                    File.Delete(file);
                }
            }
            catch (IOException)
            {
                // A leftover temp file does not affect other tests: every database name is unique.
            }
        }

        return ValueTask.CompletedTask;
    }
}
