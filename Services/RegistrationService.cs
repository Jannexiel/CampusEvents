using CampusEvents.Data;
using CampusEvents.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Services;

public enum RegistrationAttemptStatus
{
    Success,
    EventNotFound,
    Unavailable,
    Duplicate,
    Full
}

public class RegistrationService
{
    private readonly ApplicationDbContext _context;
    private readonly TimeProvider _timeProvider;

    public RegistrationService(ApplicationDbContext context, TimeProvider timeProvider)
    {
        _context = context;
        _timeProvider = timeProvider;
    }

    public async Task<RegistrationAttemptStatus> TryRegisterAsync(string userId, int eventId)
    {
        // SQLite has no row-level UPDLOCK/HOLDLOCK. Microsoft.Data.Sqlite starts this transaction with
        // BEGIN IMMEDIATE, which takes the database write lock before the Event is read, so every
        // coordinated writer (Register, Edit, DeleteConfirmed) makes its decision one at a time.
        await using var transaction = await _context.Database.BeginTransactionAsync();

        var eventItem = await _context.Events.FromSqlInterpolated($@"
                SELECT *
                FROM ""Events""
                WHERE ""Id"" = {eventId}").SingleOrDefaultAsync();

        if (eventItem is null)
        {
            await transaction.RollbackAsync();
            return RegistrationAttemptStatus.EventNotFound;
        }

        var now = _timeProvider.GetLocalNow().DateTime;

        if (eventItem.Status != EventStatus.Published || eventItem.StartDateTime <= now)
        {
            await transaction.RollbackAsync();
            return RegistrationAttemptStatus.Unavailable;
        }

        var alreadyRegistered = await _context.Registrations.AnyAsync(registration => registration.UserId == userId &&
                    registration.EventId == eventId);

        if (alreadyRegistered)
        {
            await transaction.RollbackAsync();
            return RegistrationAttemptStatus.Duplicate;
        }

        var currentRegistrationCount = await _context.Registrations.CountAsync(registration =>
                    registration.EventId == eventId);

        if (currentRegistrationCount >= eventItem.Capacity)
        {
            await transaction.RollbackAsync();
            return RegistrationAttemptStatus.Full;
        }

        var registration = new Registration
        {
            UserId = userId, EventId = eventId, CreatedAt = now
        };

        _context.Registrations.Add(registration);

        try
        {
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return RegistrationAttemptStatus.Success;
        }
        catch (DbUpdateException exception) when (IsUniqueRegistrationViolation(exception))
        {
            await transaction.RollbackAsync();
            _context.ChangeTracker.Clear();

            return RegistrationAttemptStatus.Duplicate;
        }
    }

    private static bool IsUniqueRegistrationViolation(DbUpdateException exception)
    {
        // SQLite: SQLITE_CONSTRAINT (19) with extended code SQLITE_CONSTRAINT_UNIQUE (2067).
        return exception.InnerException is SqliteException sqliteException &&
            sqliteException.SqliteErrorCode == 19 && sqliteException.SqliteExtendedErrorCode == 2067;
    }
}
