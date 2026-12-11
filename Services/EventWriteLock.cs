using CampusEvents.Data;
using CampusEvents.Models;
using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Services;

/// <summary>
/// The single Event-lock acquisition protocol for every coordinated Event writer (Register, Edit, Delete,
/// Publish, Organizer Cancel, Administrator Cancel, Registration Cancel). The caller must already have an
/// open transaction. Both statements are parameterized through FromSqlInterpolated.
/// SQL Server / Azure SQL: UPDLOCK takes an update lock on the Event row during the read and HOLDLOCK keeps
/// it (serializable semantics) until the transaction ends, so competing writers wait for the first commit.
/// SQLite has no row hints: Microsoft.Data.Sqlite opens the transaction with BEGIN IMMEDIATE, so the database
/// write lock is already held when this read runs.
/// </summary>
public static class EventWriteLock
{
    public static Task<Event?> LoadAsync(ApplicationDbContext context, int eventId)
    {
        if (context.Database.IsSqlServer())
        {
            return context.Events.FromSqlInterpolated($@"
                SELECT * FROM [Events] WITH (UPDLOCK, HOLDLOCK)
                WHERE [Id] = {eventId}").SingleOrDefaultAsync();
        }

        return context.Events.FromSqlInterpolated($@"
            SELECT * FROM ""Events""
            WHERE ""Id"" = {eventId}").SingleOrDefaultAsync();
    }
}
