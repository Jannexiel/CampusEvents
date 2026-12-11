using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Data;

/// <summary>
/// Classifies the database constraint failures that CEMS turns into expected, controlled refusals.
/// Anything else stays an unexpected fault and reaches the generic error handler.
/// SQLite: SQLITE_CONSTRAINT (19) with UNIQUE (2067), FOREIGNKEY (787) or a RESTRICT trigger (1811); it names the
/// column ("Categories.Name"), not the index. SQL Server: 2601/2627 for a unique index or key and 547 for a
/// foreign-key / check conflict; it names the index or constraint.
/// </summary>
public static class DatabaseErrors
{
    public static bool IsUniqueCategoryName(DbUpdateException exception) => exception.InnerException switch
    {
        SqliteException e => e.SqliteErrorCode == 19 && e.SqliteExtendedErrorCode == 2067 &&
            e.Message.Contains("Categories.Name", StringComparison.OrdinalIgnoreCase),
        SqlException e => (e.Number == 2601 || e.Number == 2627) &&
            e.Message.Contains("IX_Categories_Name", StringComparison.OrdinalIgnoreCase),
        _ => false
    };

    public static bool IsUniqueRegistration(DbUpdateException exception) => exception.InnerException switch
    {
        SqliteException e => e.SqliteErrorCode == 19 && e.SqliteExtendedErrorCode == 2067,
        SqlException e => (e.Number == 2601 || e.Number == 2627) &&
            e.Message.Contains("IX_Registrations_UserId_EventId", StringComparison.OrdinalIgnoreCase),
        _ => false
    };

    public static bool IsEventCategoryReference(DbUpdateException exception) => exception.InnerException switch
    {
        SqliteException e => e.SqliteErrorCode == 19 &&
            (e.SqliteExtendedErrorCode == 1811 || e.SqliteExtendedErrorCode == 787) &&
            e.Message.Contains("FOREIGN KEY", StringComparison.OrdinalIgnoreCase),
        SqlException e => e.Number == 547 &&
            e.Message.Contains("FK_Events_Categories_CategoryId", StringComparison.OrdinalIgnoreCase),
        _ => false
    };
}
