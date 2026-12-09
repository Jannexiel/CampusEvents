using CampusEvents.Data;
using CampusEvents.Models;
using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Services;

/// <summary>
/// The single Event-lock acquisition protocol for every coordinated Event writer (Register, Edit, Delete,
/// Publish, Organizer Cancel, Administrator Cancel, Registration Cancel). The caller must already have an
/// open transaction. SQLite has no UPDLOCK/HOLDLOCK row hints: Microsoft.Data.Sqlite opens the transaction
/// with BEGIN IMMEDIATE, so the database write lock is already held when this parameterized read runs.
/// </summary>
public static class EventWriteLock
{
    public static Task<Event?> LoadAsync(ApplicationDbContext context, int eventId)
    {
        return context.Events.FromSqlInterpolated($@"
            SELECT * FROM ""Events""
            WHERE ""Id"" = {eventId}").SingleOrDefaultAsync();
    }
}
