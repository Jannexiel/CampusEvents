using CampusEvents.Data;
using CampusEvents.Models;
using CampusEvents.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace CampusEvents.Tests;

/// <summary>
/// Lesson 10: the deployed application uses Azure SQL. These tests exercise the SQL Server provider path
/// (migrations, case-insensitive Category uniqueness, constraint classification, UPDLOCK/HOLDLOCK coordination)
/// against a disposable SQL Server database. They are skipped unless CEMS_TEST_SQLSERVER is set.
/// </summary>
public class SqlServerProviderTests
{
    private static readonly FakeTimeProvider Clock = CreateClock();

    private static FakeTimeProvider CreateClock()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 4, 15, 16, 0, 0, TimeSpan.Zero));
        clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("CEMS-Test-UTC-4", TimeSpan.FromHours(-4), "UTC-04", "UTC-04"));
        return clock;
    }

    private static DateTime LocalNow => Clock.GetLocalNow().DateTime;

    [SqlServerFact]
    public async Task Migrations_CreateTheSameModel_WithoutPendingChanges()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        await using var context = database.CreateMigrationsContext();

        var applied = (await context.Database.GetAppliedMigrationsAsync()).ToList();
        var all = context.Database.GetMigrations().ToList();

        Assert.NotEmpty(applied);
        Assert.Equal(all, applied);
        Assert.Empty(await context.Database.GetPendingMigrationsAsync());
        Assert.False(context.Database.HasPendingModelChanges());
    }

    [SqlServerFact]
    public async Task CategoryUniqueIndex_RejectsCaseVariant_AndIsClassifiedAsExpectedRefusal()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        await using (var context = database.CreateContext())
        {
            context.Categories.Add(new Category { Name = "Academic" });
            await context.SaveChangesAsync();
        }

        await using var duplicate = database.CreateContext();
        duplicate.Categories.Add(new Category { Name = "academic" });
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => duplicate.SaveChangesAsync());

        Assert.True(DatabaseErrors.IsUniqueCategoryName(exception));
        Assert.False(DatabaseErrors.IsEventCategoryReference(exception));

        await using var verify = database.CreateContext();
        Assert.Equal(1, await verify.Categories.CountAsync());
    }

    [SqlServerFact]
    public async Task CategoryDelete_Referenced_IsRefusedAndClassified_UnusedSucceeds()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var seeded = await SeedEventAsync(database, capacity: 5);
        int unusedId;
        await using (var context = database.CreateContext())
        {
            var unused = new Category { Name = "Unused" };
            context.Categories.Add(unused);
            await context.SaveChangesAsync();
            unusedId = unused.Id;
        }

        await using (var context = database.CreateContext())
        {
            context.Categories.Remove(await context.Categories.SingleAsync(c => c.Id == seeded.CategoryId));
            var exception = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
            Assert.True(DatabaseErrors.IsEventCategoryReference(exception));
        }

        await using (var context = database.CreateContext())
        {
            context.Categories.Remove(await context.Categories.SingleAsync(c => c.Id == unusedId));
            await context.SaveChangesAsync();
        }

        await using var verify = database.CreateContext();
        Assert.True(await verify.Categories.AnyAsync(c => c.Id == seeded.CategoryId));
        Assert.False(await verify.Categories.AnyAsync(c => c.Id == unusedId));
        Assert.True(await verify.Events.AnyAsync(e => e.Id == seeded.EventId));
    }

    [SqlServerFact]
    public async Task RegistrationUniqueIndex_DuplicateRow_IsClassifiedAsDuplicate()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var seeded = await SeedEventAsync(database, capacity: 5);
        var participant = await SeedUserAsync(database, "p1");

        await using (var context = database.CreateContext())
        {
            context.Registrations.Add(new Registration { UserId = participant, EventId = seeded.EventId, CreatedAt = LocalNow });
            await context.SaveChangesAsync();
        }

        await using var duplicate = database.CreateContext();
        duplicate.Registrations.Add(new Registration { UserId = participant, EventId = seeded.EventId, CreatedAt = LocalNow });
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => duplicate.SaveChangesAsync());
        Assert.True(DatabaseErrors.IsUniqueRegistration(exception));
    }

    [SqlServerFact]
    public async Task CompetingRequests_ForLastSeat_OnlyOnePersists()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var seeded = await SeedEventAsync(database, capacity: 1);
        var first = await SeedUserAsync(database, "p1");
        var second = await SeedUserAsync(database, "p2");

        await using var contextA = database.CreateContext();
        await using var contextB = database.CreateContext();
        var results = await Task.WhenAll(
            Task.Run(() => new RegistrationService(contextA, Clock).TryRegisterAsync(first, seeded.EventId)),
            Task.Run(() => new RegistrationService(contextB, Clock).TryRegisterAsync(second, seeded.EventId)));

        Assert.Single(results, r => r == RegistrationAttemptStatus.Success);
        Assert.Single(results, r => r == RegistrationAttemptStatus.Full);

        await using var verify = database.CreateContext();
        Assert.Equal(1, await verify.Registrations.CountAsync(r => r.EventId == seeded.EventId));
    }

    [SqlServerFact]
    public async Task EventWriteLock_HoldsTheRow_SecondWriterSeesFirstCommittedState()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var seeded = await SeedEventAsync(database, capacity: 5);
        var participant = await SeedUserAsync(database, "p1");

        await using var holder = database.CreateContext();
        await using var transaction = await holder.Database.BeginTransactionAsync();
        try
        {
            var locked = await EventWriteLock.LoadAsync(holder, seeded.EventId);
            Assert.NotNull(locked);

            await using var writerContext = database.CreateContext();
            var writer = Task.Run(() => new RegistrationService(writerContext, Clock).TryRegisterAsync(participant, seeded.EventId));

            await Task.Delay(TimeSpan.FromMilliseconds(500));
            Assert.False(writer.IsCompleted, "The second writer must wait for the Event row lock.");

            locked!.Status = EventStatus.Cancelled;
            await holder.SaveChangesAsync();
            await transaction.CommitAsync();

            var result = await writer.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Equal(RegistrationAttemptStatus.Unavailable, result);
        }
        finally
        {
            if (holder.Database.CurrentTransaction is not null)
            {
                await transaction.RollbackAsync();
            }
        }

        await using var verify = database.CreateContext();
        Assert.Equal(0, await verify.Registrations.CountAsync(r => r.EventId == seeded.EventId));
        Assert.Equal(EventStatus.Cancelled, (await verify.Events.SingleAsync(e => e.Id == seeded.EventId)).Status);
    }

    private static async Task<string> SeedUserAsync(IsolatedSqlServerDatabase database, string name)
    {
        await using var context = database.CreateContext();
        var user = new ApplicationUser
        {
            Id = $"{name}-{Guid.NewGuid():N}",
            UserName = $"{name}@example.test",
            NormalizedUserName = $"{name}@EXAMPLE.TEST".ToUpperInvariant(),
            Email = $"{name}@example.test",
            NormalizedEmail = $"{name}@EXAMPLE.TEST".ToUpperInvariant(),
            DisplayName = name,
            SecurityStamp = Guid.NewGuid().ToString()
        };
        context.Users.Add(user);
        await context.SaveChangesAsync();
        return user.Id;
    }

    private static async Task<(int EventId, int CategoryId)> SeedEventAsync(IsolatedSqlServerDatabase database, int capacity)
    {
        var organizer = await SeedUserAsync(database, "organizer");
        await using var context = database.CreateContext();
        var category = new Category { Name = $"Category {Guid.NewGuid():N}"[..20] };
        context.Categories.Add(category);
        await context.SaveChangesAsync();

        var start = LocalNow.AddDays(10);
        var eventItem = new Event
        {
            Title = "SQL Server lock test",
            Description = "Fictional Event for the SQL Server provider tests.",
            Location = "Test Hall",
            StartDateTime = start,
            EndDateTime = start.AddHours(2),
            Capacity = capacity,
            Status = EventStatus.Published,
            CreatedAt = LocalNow,
            CategoryId = category.Id,
            OrganizerId = organizer
        };
        context.Events.Add(eventItem);
        await context.SaveChangesAsync();
        return (eventItem.Id, category.Id);
    }
}
