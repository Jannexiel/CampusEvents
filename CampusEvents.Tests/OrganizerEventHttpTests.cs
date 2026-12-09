using System.Net;
using System.Text.RegularExpressions;
using CampusEvents.Models;
using CampusEvents.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace CampusEvents.Tests;

public partial class OrganizerEventHttpTests
{
    private const string OwnerEmail = "owner@example.test";
    private const string OtherEmail = "other@example.test";
    private const string ParticipantEmail = "participant@example.test";
    private const string Password = "CampusTestPassword1!";

    private static FakeTimeProvider FixedClock()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 4, 15, 16, 0, 0, TimeSpan.Zero));
        clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("CemsFixedUtcMinus4", TimeSpan.FromHours(-4),
            "CEMS fixed UTC-04 test zone", "CEMS fixed UTC-04 test zone"));
        return clock;
    }

    private static WebApplicationFactory<Program> CreateHost(IsolatedSqliteDatabase database, TimeProvider clock,
        Action<IWebHostBuilder>? configure = null)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            // Testing: no Development seeding and no user secrets.
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:DefaultConnection", database.ConnectionString);
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
            });
            configure?.Invoke(builder); // Lesson 9: test-specific settings (limiter window, log capture, gates).
        });
    }

    private static HttpClient Browser(WebApplicationFactory<Program> host)
    {
        return host.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost")
        });
    }

    private static Uri Location(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var raw = Assert.IsType<Uri>(response.Headers.Location);
        var destination = raw.IsAbsoluteUri ? raw : new Uri(new Uri("https://localhost"), raw);
        Assert.Equal("https", destination.Scheme);
        Assert.Equal("localhost", destination.Host);
        return destination;
    }

    private static async Task<string> FormTokenAsync(HttpClient browser, string path)
    {
        var response = await browser.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        var match = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        Assert.True(match.Success, "Expected the server-rendered antiforgery token.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private static async Task SignInAsync(HttpClient browser, string email)
    {
        var token = await FormTokenAsync(browser, "/Account/Login");
        var post = new Dictionary<string, string>
        {
            ["Email"] = email,
            ["Password"] = Password,
            ["ReturnUrl"] = "/Events/Manage",
            ["__RequestVerificationToken"] = token
        };
        var response = await browser.PostAsync("/Account/Login", new FormUrlEncodedContent(post));
        Assert.Equal("/Events/Manage", Location(response).AbsolutePath);
        Assert.True(response.Headers.TryGetValues("Set-Cookie", out var cookies));
        Assert.Contains(".AspNetCore.Identity.Application", string.Join(";", cookies!));
    }

    private static async Task<(string ownerId, string otherId)> AccountsAsync(WebApplicationFactory<Program> host)
    {
        using var scope = host.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var role = await roles.CreateAsync(new IdentityRole(RoleNames.Organizer));
        Assert.True(role.Succeeded);

        async Task<ApplicationUser> Add(string email, bool organizer)
        {
            var user = new ApplicationUser { UserName = email, Email = email, DisplayName = email };
            var created = await users.CreateAsync(user, Password);
            Assert.True(created.Succeeded);
            if (organizer)
            {
                var assigned = await users.AddToRoleAsync(user, RoleNames.Organizer);
                Assert.True(assigned.Succeeded);
            }
            return user;
        }

        var owner = await Add(OwnerEmail, true);
        var other = await Add(OtherEmail, true);
        await Add(ParticipantEmail, false); // Authenticated baseline: no Participant role.
        return (owner.Id, other.Id);
    }

    private static async Task<int> CategoryAsync(IsolatedSqliteDatabase database)
    {
        await using var db = database.CreateContext();
        var category = new Category { Name = "Academic" };
        db.Categories.Add(category);
        await db.SaveChangesAsync();
        return category.Id;
    }

    private static async Task<int> EventAsync(
        IsolatedSqliteDatabase database, int categoryId, string ownerId, string title, EventStatus status)
    {
        await using var db = database.CreateContext();
        var item = new Event
        {
            Title = title,
            Description = "Existing description",
            Location = "Library Room 7",
            CategoryId = categoryId,
            StartDateTime = new DateTime(2026, 5, 1, 10, 0, 0),
            EndDateTime = new DateTime(2026, 5, 1, 12, 0, 0),
            Capacity = 30,
            CreatedAt = new DateTime(2026, 4, 1, 9, 0, 0),
            OrganizerId = ownerId,
            Status = status
        };
        db.Events.Add(item);
        await db.SaveChangesAsync();
        return item.Id;
    }

    private static Dictionary<string, string> ValidFields(int categoryId, string token)
    {
        return new Dictionary<string, string>
        {
            ["Title"] = "Robotics Workshop",
            ["Description"] = "Hands-on lab",
            ["CategoryId"] = categoryId.ToString(),
            ["Location"] = "Engineering Hall",
            ["StartDateTime"] = "2026-05-08T10:00",
            ["EndDateTime"] = "2026-05-08T12:00",
            ["Capacity"] = "40",
            ["__RequestVerificationToken"] = token
        };
    }

    private static Task<HttpResponseMessage> SendFormAsync(
        HttpClient browser, string path, Dictionary<string, string> fields)
    {
        return browser.PostAsync(path, new FormUrlEncodedContent(fields));
    }

    private static async Task<Event> ReadEventAsync(IsolatedSqliteDatabase database, int id)
    {
        await using var db = database.CreateContext();
        return await db.Events.AsNoTracking().SingleAsync(e => e.Id == id);
    }

    private static string[] EventFields(Event item) => new[]
    {
        item.Title, item.Description, item.Location,
        item.CategoryId.ToString(), item.StartDateTime.ToString("O"),
        item.EndDateTime.ToString("O"), item.Capacity.ToString(),
        item.OrganizerId, item.Status.ToString(), item.CreatedAt.ToString("O")
    };

    // R1
    [Fact]
    public async Task Manage_RealRoleAndOwnerScoping_IsEnforced()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, otherId) = await AccountsAsync(host);
        var category = await CategoryAsync(database);
        await EventAsync(database, category, ownerId, "My Draft", EventStatus.Draft);
        await EventAsync(database, category, ownerId, "My Published", EventStatus.Published);
        await EventAsync(database, category, ownerId, "My Cancelled", EventStatus.Cancelled);
        await EventAsync(database, category, otherId, "Private Rival Draft", EventStatus.Draft);

        using var anonymous = Browser(host);
        Assert.Equal("/Account/Login", Location(await anonymous.GetAsync("/Events/Manage")).AbsolutePath);

        using var participant = Browser(host);
        await SignInAsync(participant, ParticipantEmail);
        // For this conventional MVC page, cookie authorization redirects to AccessDenied.
        var denied = Location(await participant.GetAsync("/Events/Manage"));
        Assert.Equal("/Account/AccessDenied", denied.AbsolutePath);

        using var organizer = Browser(host);
        await SignInAsync(organizer, OwnerEmail);
        var result = await organizer.GetAsync("/Events/Manage");
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var html = await result.Content.ReadAsStringAsync();
        Assert.Contains("My Draft", html);
        Assert.Contains("My Published", html);
        Assert.Contains("My Cancelled", html);
        Assert.DoesNotContain("Private Rival Draft", html);
    }

    // R2
    [Fact]
    public async Task Create_ValidPost_ForcesAuthenticatedOwnerAndDraft()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        var clock = FixedClock();
        using var host = CreateHost(database, clock);
        var (ownerId, otherId) = await AccountsAsync(host);
        var category = await CategoryAsync(database);
        var existing = await EventAsync(database, category, otherId, "Unrelated Event", EventStatus.Draft);
        var before = EventFields(await ReadEventAsync(database, existing));

        using var browser = Browser(host);
        await SignInAsync(browser, OwnerEmail);
        var fields = ValidFields(category, await FormTokenAsync(browser, "/Events/Create"));
        fields["OrganizerId"] = otherId; // Forged fields must not bind to EventInputModel.
        fields["Status"] = "Published";
        fields["CreatedAt"] = "2000-01-01T00:00:00";

        var result = await SendFormAsync(browser, "/Events/Create", fields);
        Assert.Equal("/Events/Manage", Location(result).AbsolutePath); // PRG

        await using var db = database.CreateContext();
        var created = await db.Events.AsNoTracking().SingleAsync(e => e.Title == "Robotics Workshop");
        Assert.Equal(ownerId, created.OrganizerId);
        Assert.Equal(EventStatus.Draft, created.Status);
        Assert.Equal(clock.GetLocalNow().DateTime, created.CreatedAt);
        Assert.Equal(40, created.Capacity);
        Assert.Equal(category, created.CategoryId);
        Assert.Equal(2, await db.Events.CountAsync());
        Assert.Equal(before, EventFields(await ReadEventAsync(database, existing)));
    }

    // R3
    [Theory]
    [InlineData("required")]
    [InlineData("whitespace")]
    [InlineData("time")]
    [InlineData("capacity")]
    [InlineData("category")]
    public async Task Create_InvalidInput_RedisplaysFormWithoutWrite(string invalid)
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, _) = await AccountsAsync(host);
        var category = await CategoryAsync(database);
        var sentinel = await EventAsync(database, category, ownerId, "Stable Existing Draft", EventStatus.Draft);
        var snapshot = EventFields(await ReadEventAsync(database, sentinel));

        using var browser = Browser(host);
        await SignInAsync(browser, OwnerEmail);
        var fields = ValidFields(category, await FormTokenAsync(browser, "/Events/Create"));
        switch (invalid)
        {
            case "required": fields["Title"] = ""; break;
            case "whitespace": fields["Title"] = "   "; break;
            case "time": fields["EndDateTime"] = "2026-05-08T09:00"; break;
            case "capacity": fields["Capacity"] = "0"; break;
            case "category": fields["CategoryId"] = "999999"; break;
        }

        var result = await SendFormAsync(browser, "/Events/Create", fields);
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var html = await result.Content.ReadAsStringAsync();
        Assert.Contains("Engineering Hall", html); // Submitted valid input retained.
        Assert.Contains("Academic", html);         // Options rebuilt.
        Assert.Contains("validation-summary", html);
        Assert.Contains(invalid switch
        {
            "required" => "Title",
            "whitespace" => "Title",
            "time" => "End date and time must be after",
            "capacity" => "Capacity must be greater than zero",
            _ => "Select an existing Category"
        }, html);

        await using var db = database.CreateContext();
        Assert.Equal(1, await db.Events.CountAsync());
        Assert.Equal(snapshot, EventFields(await ReadEventAsync(database, sentinel)));
    }

    // Guided exercise: the exact chronology boundary (End == Start) is also rejected.
    [Fact]
    public async Task Create_EndEqualsStart_IsRejectedAtExactBoundary()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, _) = await AccountsAsync(host);
        var category = await CategoryAsync(database);
        var sentinel = await EventAsync(database, category, ownerId, "Stable Existing Draft", EventStatus.Draft);
        var snapshot = EventFields(await ReadEventAsync(database, sentinel));

        using var browser = Browser(host);
        await SignInAsync(browser, OwnerEmail);
        var fields = ValidFields(category, await FormTokenAsync(browser, "/Events/Create"));
        fields["EndDateTime"] = fields["StartDateTime"]; // exactly the same instant

        var result = await SendFormAsync(browser, "/Events/Create", fields);
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var html = await result.Content.ReadAsStringAsync();
        Assert.Contains("End date and time must be after the start date and time.", html);
        Assert.Contains("Robotics Workshop", html);
        Assert.Contains("Engineering Hall", html);
        Assert.Contains("Academic", html);

        await using var db = database.CreateContext();
        Assert.Equal(1, await db.Events.CountAsync());
        Assert.Equal(snapshot, EventFields(await ReadEventAsync(database, sentinel)));
    }

    // R4 — updated in Lesson 6: foreign → 404; owned Cancelled → redirect with refusal; row unchanged.
    [Theory]
    [InlineData("foreign")]
    [InlineData("cancelled")]
    public async Task Edit_ForeignOrIneligibleEvent_DoesNotMutate(string kind)
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, otherId) = await AccountsAsync(host);
        var category = await CategoryAsync(database);
        var id = await EventAsync(database, category, kind == "foreign" ? otherId : ownerId, "Protected Original Event",
            kind == "cancelled" ? EventStatus.Cancelled : EventStatus.Draft);
        var snapshot = EventFields(await ReadEventAsync(database, id));
        using var browser = Browser(host);
        await SignInAsync(browser, OwnerEmail);

        var get = await browser.GetAsync($"/Events/Edit/{id}");
        if (kind == "foreign") Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        else Assert.Equal("/Events/Manage", Location(get).AbsolutePath);

        var fields = ValidFields(category, await FormTokenAsync(browser, "/Events/Create"));
        fields["Title"] = "Forged Update";
        fields["OrganizerId"] = ownerId;
        fields["Status"] = "Draft";
        var post = await SendFormAsync(browser, $"/Events/Edit/{id}", fields);
        if (kind == "foreign") Assert.Equal(HttpStatusCode.NotFound, post.StatusCode);
        else Assert.Equal("/Events/Manage", Location(post).AbsolutePath);

        Assert.Equal(snapshot, EventFields(await ReadEventAsync(database, id)));
    }

    // R5
    [Fact]
    public async Task Edit_OwnedDraft_ValidAndInvalidPosts_PreserveBoundaries()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, otherId) = await AccountsAsync(host);
        var category = await CategoryAsync(database);
        var id = await EventAsync(database, category, ownerId, "Original Draft", EventStatus.Draft);
        var unrelated = await EventAsync(database, category, otherId, "Other Draft", EventStatus.Draft);
        var unrelatedBefore = EventFields(await ReadEventAsync(database, unrelated));
        var initial = await ReadEventAsync(database, id);

        using var browser = Browser(host);
        await SignInAsync(browser, OwnerEmail);
        var token = await FormTokenAsync(browser, $"/Events/Edit/{id}");
        var fields = ValidFields(category, token);
        fields["Title"] = "Saved Draft Update";
        fields["OrganizerId"] = otherId;
        fields["Status"] = "Published";

        var saved = await SendFormAsync(browser, $"/Events/Edit/{id}", fields);
        Assert.Equal("/Events/Manage", Location(saved).AbsolutePath);
        var persisted = await ReadEventAsync(database, id);
        Assert.Equal("Saved Draft Update", persisted.Title);
        Assert.Equal(ownerId, persisted.OrganizerId);
        Assert.Equal(EventStatus.Draft, persisted.Status);
        Assert.Equal(initial.CreatedAt, persisted.CreatedAt);
        Assert.Equal("Hands-on lab", persisted.Description);
        var validState = EventFields(persisted);

        var invalid = ValidFields(category, await FormTokenAsync(browser, $"/Events/Edit/{id}"));
        invalid["Title"] = "Not Persisted";
        invalid["EndDateTime"] = "2026-05-08T08:00";
        var rejected = await SendFormAsync(browser, $"/Events/Edit/{id}", invalid);
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        var html = await rejected.Content.ReadAsStringAsync();
        Assert.Contains("Not Persisted", html);
        Assert.Contains("End date and time must be after", html);
        Assert.Contains("Academic", html);
        Assert.Equal(validState, EventFields(await ReadEventAsync(database, id)));
        Assert.Equal(unrelatedBefore, EventFields(await ReadEventAsync(database, unrelated)));
    }

    // Guided exercise: attempt ownership and protected-field tampering.
    // Two SQL-backed Organizers each own a separate Draft. A valid-looking Edit aimed at the
    // other Organizer's route ID is refused, and forged OrganizerId/Status fields on Create are ignored.
    [Fact]
    public async Task Tampering_ForeignRouteIdAndForgedCreateFields_AreRejectedOrIgnored()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, otherId) = await AccountsAsync(host);
        var category = await CategoryAsync(database);
        var ownerDraft = await EventAsync(database, category, ownerId, "Owner Draft", EventStatus.Draft);
        var otherDraft = await EventAsync(database, category, otherId, "Other Organizer Draft", EventStatus.Draft);
        var ownerBefore = EventFields(await ReadEventAsync(database, ownerDraft));
        var otherBefore = EventFields(await ReadEventAsync(database, otherDraft));

        // Role membership is a separate decision from the owner predicate: both accounts are Organizers.
        using (var scope = host.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True(await users.IsInRoleAsync((await users.FindByIdAsync(ownerId))!, RoleNames.Organizer));
            Assert.True(await users.IsInRoleAsync((await users.FindByIdAsync(otherId))!, RoleNames.Organizer));
        }

        using var browser = Browser(host);
        await SignInAsync(browser, OwnerEmail);

        // 1) Valid-looking Edit using the other Organizer's route ID, with a token from an authorized GET.
        var editFields = ValidFields(category, await FormTokenAsync(browser, $"/Events/Edit/{ownerDraft}"));
        editFields["Title"] = "Hijacked Title";
        var edit = await SendFormAsync(browser, $"/Events/Edit/{otherDraft}", editFields);
        Assert.Equal(HttpStatusCode.NotFound, edit.StatusCode);

        // 2) Create with unexpected protected fields.
        var createFields = ValidFields(category, await FormTokenAsync(browser, "/Events/Create"));
        createFields["OrganizerId"] = otherId;
        createFields["Status"] = "Published";
        var create = await SendFormAsync(browser, "/Events/Create", createFields);
        Assert.Equal("/Events/Manage", Location(create).AbsolutePath);

        // Before/after database evidence.
        Assert.Equal(otherBefore, EventFields(await ReadEventAsync(database, otherDraft)));
        Assert.Equal(ownerBefore, EventFields(await ReadEventAsync(database, ownerDraft)));
        await using var db = database.CreateContext();
        Assert.Equal(3, await db.Events.CountAsync());
        var created = await db.Events.AsNoTracking().SingleAsync(e => e.Title == "Robotics Workshop");
        Assert.Equal(ownerId, created.OrganizerId);
        Assert.Equal(EventStatus.Draft, created.Status);
    }

    // ---------------- Lesson 6 — lifecycle HTTP and persistence tests ----------------

    private static async Task SetStartAsync(IsolatedSqliteDatabase database, int id, DateTime start)
    {
        await using var db = database.CreateContext();
        var item = await db.Events.SingleAsync(e => e.Id == id);
        item.StartDateTime = start;
        item.EndDateTime = start.AddHours(2);
        await db.SaveChangesAsync();
    }

    private static async Task<HttpResponseMessage> CommandAsync(HttpClient browser, string path)
    {
        var token = await FormTokenAsync(browser, "/Events/Create");
        var fields = new Dictionary<string, string> { ["__RequestVerificationToken"] = token };
        return await SendFormAsync(browser, path, fields);
    }

    [Fact]
    public async Task Publish_OwnedFutureDraft_UpdatesStateAndPublicDiscovery()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, _) = await AccountsAsync(host);
        var category = await CategoryAsync(database);
        var id = await EventAsync(database, category, ownerId, "Future Robotics Forum", EventStatus.Draft);
        using var organizer = Browser(host);
        using var visitor = Browser(host);
        await SignInAsync(organizer, OwnerEmail);

        var query = $"/Events?search=Robotics&categoryId={category}&pageSize=25";
        var before = await visitor.GetAsync(query);
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        Assert.DoesNotContain("Future Robotics Forum", await before.Content.ReadAsStringAsync());

        var publish = await CommandAsync(organizer, $"/Events/Publish/{id}");
        Assert.Equal("/Events/Manage", Location(publish).AbsolutePath);
        Assert.Equal(EventStatus.Published, (await ReadEventAsync(database, id)).Status);
        var published = await visitor.GetAsync(query);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        Assert.Contains("Future Robotics Forum", await published.Content.ReadAsStringAsync());

        var cancel = await CommandAsync(organizer, $"/Events/Cancel/{id}");
        Assert.Equal("/Events/Manage", Location(cancel).AbsolutePath);
        Assert.Equal(EventStatus.Cancelled, (await ReadEventAsync(database, id)).Status);
        var absent = await visitor.GetAsync(query);
        Assert.Equal(HttpStatusCode.OK, absent.StatusCode);
        Assert.DoesNotContain("Future Robotics Forum", await absent.Content.ReadAsStringAsync());
        var details = await visitor.GetAsync($"/Events/Details/{id}");
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        Assert.Contains("This Event has been cancelled", await details.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("published")]
    [InlineData("cancelled")]
    [InlineData("at-start")]
    [InlineData("past-start")]
    public async Task Publish_RejectedStatesOrTimes_NeverWrite(string reason)
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        var clock = FixedClock();
        using var host = CreateHost(database, clock);
        var (ownerId, _) = await AccountsAsync(host);
        var category = await CategoryAsync(database);
        var status = reason switch
        {
            "published" => EventStatus.Published,
            "cancelled" => EventStatus.Cancelled,
            _ => EventStatus.Draft
        };
        var id = await EventAsync(database, category, ownerId, "Guarded Event", status);
        var now = clock.GetLocalNow().DateTime;
        if (reason == "at-start") await SetStartAsync(database, id, now);
        if (reason == "past-start") await SetStartAsync(database, id, now.AddMinutes(-1));
        var snapshot = EventFields(await ReadEventAsync(database, id));
        using var browser = Browser(host);
        await SignInAsync(browser, OwnerEmail);

        var response = await CommandAsync(browser, $"/Events/Publish/{id}");
        Assert.Equal("/Events/Manage", Location(response).AbsolutePath);
        Assert.Equal(snapshot, EventFields(await ReadEventAsync(database, id)));
        var feedback = await browser.GetAsync("/Events/Manage");
        Assert.Contains("error-message", await feedback.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("draft")]
    [InlineData("cancelled")]
    [InlineData("at-start")]
    [InlineData("past-start")]
    public async Task Cancel_RefusesIneligibleStateOrStart(string reason)
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        var clock = FixedClock();
        using var host = CreateHost(database, clock);
        var (ownerId, _) = await AccountsAsync(host);
        var category = await CategoryAsync(database);
        var status = reason switch
        {
            "draft" => EventStatus.Draft,
            "cancelled" => EventStatus.Cancelled,
            _ => EventStatus.Published
        };
        var id = await EventAsync(database, category, ownerId, "Guarded Cancel", status);
        var now = clock.GetLocalNow().DateTime;
        if (reason == "at-start") await SetStartAsync(database, id, now);
        if (reason == "past-start") await SetStartAsync(database, id, now.AddMinutes(-1));
        var snapshot = EventFields(await ReadEventAsync(database, id));
        using var browser = Browser(host);
        await SignInAsync(browser, OwnerEmail);

        Assert.Equal("/Events/Manage", Location(await CommandAsync(browser, $"/Events/Cancel/{id}")).AbsolutePath);
        Assert.Equal(snapshot, EventFields(await ReadEventAsync(database, id)));
        var feedback = await browser.GetAsync("/Events/Manage");
        Assert.Contains("error-message", await feedback.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Delete_ConfirmationGetIsSafe_AndPostDeletesDraft()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, _) = await AccountsAsync(host);
        var category = await CategoryAsync(database);
        var id = await EventAsync(database, category, ownerId, "Disposable Draft", EventStatus.Draft);
        var snapshot = EventFields(await ReadEventAsync(database, id));
        using var browser = Browser(host);
        await SignInAsync(browser, OwnerEmail);

        var confirmation = await browser.GetAsync($"/Events/Delete/{id}");
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
        Assert.Contains("Permanently Delete Draft", await confirmation.Content.ReadAsStringAsync());
        Assert.Equal(snapshot, EventFields(await ReadEventAsync(database, id)));
        var safeGet = await browser.GetAsync($"/Events/DeleteConfirmed/{id}");
        // Troubleshooting: endpoint routing matches the POST-only path and answers 405 (Method Not Allowed) on this host.
        Assert.Equal(HttpStatusCode.MethodNotAllowed, safeGet.StatusCode);
        Assert.Equal(snapshot, EventFields(await ReadEventAsync(database, id)));

        Assert.Equal("/Events/Manage", Location(await CommandAsync(browser, $"/Events/DeleteConfirmed/{id}")).AbsolutePath);
        await using var verify = database.CreateContext();
        Assert.False(await verify.Events.AnyAsync(e => e.Id == id));
    }

    [Theory]
    [InlineData("published")]
    [InlineData("cancelled")]
    [InlineData("foreign")]
    public async Task Delete_RefusesPublishedCancelledAndForeign(string reason)
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, otherId) = await AccountsAsync(host);
        var category = await CategoryAsync(database);
        var id = await EventAsync(database, category, reason == "foreign" ? otherId : ownerId,
            "Retained Event", reason == "published" ? EventStatus.Published :
            reason == "cancelled" ? EventStatus.Cancelled : EventStatus.Draft);
        var snapshot = EventFields(await ReadEventAsync(database, id));
        using var browser = Browser(host);
        await SignInAsync(browser, OwnerEmail);

        Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync($"/Events/Delete/{id}")).StatusCode);
        var response = await CommandAsync(browser, $"/Events/DeleteConfirmed/{id}");
        if (reason == "foreign") Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        else Assert.Equal("/Events/Manage", Location(response).AbsolutePath);
        Assert.Equal(snapshot, EventFields(await ReadEventAsync(database, id)));
    }

    [Fact]
    public async Task Edit_Published_ValidAndInvalidChanges()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, otherId) = await AccountsAsync(host);
        var category = await CategoryAsync(database);
        var id = await EventAsync(database, category, ownerId, "Original Published", EventStatus.Published);
        var created = (await ReadEventAsync(database, id)).CreatedAt;
        using var browser = Browser(host);
        await SignInAsync(browser, OwnerEmail);
        var token = await FormTokenAsync(browser, $"/Events/Edit/{id}");
        var fields = ValidFields(category, token);
        fields["Title"] = "Revised Published Event";
        fields["OrganizerId"] = otherId;
        fields["Status"] = "Cancelled";
        fields["CreatedAt"] = "2000-01-01T00:00:00";

        Assert.Equal("/Events/Manage", Location(await SendFormAsync(browser, $"/Events/Edit/{id}", fields)).AbsolutePath);
        var saved = await ReadEventAsync(database, id);
        Assert.Equal("Revised Published Event", saved.Title);
        Assert.Equal("Hands-on lab", saved.Description);
        Assert.Equal(category, saved.CategoryId);
        Assert.Equal("Engineering Hall", saved.Location);
        Assert.Equal(new DateTime(2026, 5, 8, 10, 0, 0), saved.StartDateTime);
        Assert.Equal(new DateTime(2026, 5, 8, 12, 0, 0), saved.EndDateTime);
        Assert.Equal(40, saved.Capacity);
        Assert.Equal(ownerId, saved.OrganizerId);
        Assert.Equal(EventStatus.Published, saved.Status);
        Assert.Equal(created, saved.CreatedAt);

        fields["CategoryId"] = "999999";
        fields["Title"] = "Not Saved";
        var invalid = await SendFormAsync(browser, $"/Events/Edit/{id}", fields);
        Assert.Equal(HttpStatusCode.OK, invalid.StatusCode);
        var html = await invalid.Content.ReadAsStringAsync();
        Assert.Contains("Select an existing Category", html);
        Assert.Equal(EventFields(saved), EventFields(await ReadEventAsync(database, id)));
    }

    [Fact]
    public async Task Edit_CancelledIsRefused()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, _) = await AccountsAsync(host);
        var category = await CategoryAsync(database);
        var id = await EventAsync(database, category, ownerId, "Frozen Cancelled", EventStatus.Cancelled);
        var snapshot = EventFields(await ReadEventAsync(database, id));
        using var browser = Browser(host);
        await SignInAsync(browser, OwnerEmail);

        Assert.Equal("/Events/Manage", Location(await browser.GetAsync($"/Events/Edit/{id}")).AbsolutePath);
        var fields = ValidFields(category, await FormTokenAsync(browser, "/Events/Create"));
        Assert.Equal("/Events/Manage", Location(await SendFormAsync(browser, $"/Events/Edit/{id}", fields)).AbsolutePath);
        Assert.Equal(snapshot, EventFields(await ReadEventAsync(database, id)));
    }

    [Theory]
    [InlineData("Publish")]
    [InlineData("Cancel")]
    [InlineData("DeleteConfirmed")]
    [InlineData("Edit")]
    public async Task LifecyclePosts_RequireRoleAndAntiforgery(string action)
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, _) = await AccountsAsync(host);
        var category = await CategoryAsync(database);
        var id = await EventAsync(database, category, ownerId, "Protected Draft", EventStatus.Draft);
        var snapshot = EventFields(await ReadEventAsync(database, id));
        var path = $"/Events/{action}/{id}";

        using var anonymous = Browser(host);
        var anonymousResponse = await anonymous.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string>()));
        Assert.Equal("/Account/Login", Location(anonymousResponse).AbsolutePath);

        using var participant = Browser(host);
        await SignInAsync(participant, ParticipantEmail);
        var participantToken = await FormTokenAsync(participant, "/Participant");
        var fields = new Dictionary<string, string> { ["__RequestVerificationToken"] = participantToken };
        var forbidden = await SendFormAsync(participant, path, fields);
        Assert.Equal("/Account/AccessDenied", Location(forbidden).AbsolutePath);

        using var organizer = Browser(host);
        await SignInAsync(organizer, OwnerEmail);
        var noToken = await organizer.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string>()));
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        Assert.Equal(snapshot, EventFields(await ReadEventAsync(database, id)));
    }

    [Theory]
    [InlineData("Publish")]
    [InlineData("Cancel")]
    public async Task Lifecycle_ForeignOwnerCannotMutate(string action)
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (_, otherId) = await AccountsAsync(host);
        var category = await CategoryAsync(database);
        var status = action == "Publish" ? EventStatus.Draft : EventStatus.Published;
        var id = await EventAsync(database, category, otherId, "Other Organizer Event", status);
        var snapshot = EventFields(await ReadEventAsync(database, id));
        using var browser = Browser(host);
        await SignInAsync(browser, OwnerEmail);

        var result = await CommandAsync(browser, $"/Events/{action}/{id}");
        Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);
        Assert.Equal(snapshot, EventFields(await ReadEventAsync(database, id)));
    }

    // ---------------- Lesson 6 — guided exercises ----------------

    // Exercise: challenge the boundary-time rule (Publish). Start one second before, exactly at,
    // and one second after the fixed application-local time; End stays two hours after Start.
    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public async Task Publish_StartBoundaryAroundFixedNow(int offsetSeconds, bool shouldPublish)
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        var clock = FixedClock();
        using var host = CreateHost(database, clock);
        var (ownerId, _) = await AccountsAsync(host);
        var category = await CategoryAsync(database);
        var id = await EventAsync(database, category, ownerId, "Boundary Draft", EventStatus.Draft);
        await SetStartAsync(database, id, clock.GetLocalNow().DateTime.AddSeconds(offsetSeconds));
        var before = EventFields(await ReadEventAsync(database, id));
        using var browser = Browser(host);
        await SignInAsync(browser, OwnerEmail);

        Assert.Equal("/Events/Manage", Location(await CommandAsync(browser, $"/Events/Publish/{id}")).AbsolutePath);
        var after = EventFields(await ReadEventAsync(database, id));
        var expected = (string[])before.Clone();
        if (shouldPublish) expected[8] = EventStatus.Published.ToString();
        Assert.Equal(expected, after);
    }

    // Exercise challenge: the same three instants for Cancel on a Published Event.
    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public async Task Cancel_StartBoundaryAroundFixedNow(int offsetSeconds, bool shouldCancel)
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        var clock = FixedClock();
        using var host = CreateHost(database, clock);
        var (ownerId, _) = await AccountsAsync(host);
        var category = await CategoryAsync(database);
        var id = await EventAsync(database, category, ownerId, "Boundary Published", EventStatus.Published);
        await SetStartAsync(database, id, clock.GetLocalNow().DateTime.AddSeconds(offsetSeconds));
        var before = EventFields(await ReadEventAsync(database, id));
        using var browser = Browser(host);
        await SignInAsync(browser, OwnerEmail);

        Assert.Equal("/Events/Manage", Location(await CommandAsync(browser, $"/Events/Cancel/{id}")).AbsolutePath);
        var after = EventFields(await ReadEventAsync(database, id));
        var expected = (string[])before.Clone();
        if (shouldCancel) expected[8] = EventStatus.Cancelled.ToString();
        Assert.Equal(expected, after);
    }

    // Exercise: test forged ownership across lifecycle commands. Organizer B (other) uses a legitimate
    // token from its own session and replaces each route ID with Organizer A's eligible Event ID.
    [Fact]
    public async Task ForgedOwnership_AcrossLifecycleCommands_IsRefused()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerAId, organizerBId) = await AccountsAsync(host);
        var category = await CategoryAsync(database);
        var draftA = await EventAsync(database, category, ownerAId, "A Draft", EventStatus.Draft);
        var publishedA = await EventAsync(database, category, ownerAId, "A Published", EventStatus.Published);
        var ownBDraft = await EventAsync(database, category, organizerBId, "B Draft", EventStatus.Draft);
        var draftBefore = EventFields(await ReadEventAsync(database, draftA));
        var publishedBefore = EventFields(await ReadEventAsync(database, publishedA));

        using var organizerB = Browser(host);
        await SignInAsync(organizerB, OtherEmail);

        Assert.Equal(HttpStatusCode.NotFound, (await CommandAsync(organizerB, $"/Events/Publish/{draftA}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await CommandAsync(organizerB, $"/Events/Cancel/{publishedA}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await CommandAsync(organizerB, $"/Events/DeleteConfirmed/{draftA}")).StatusCode);

        var edit = ValidFields(category, await FormTokenAsync(organizerB, $"/Events/Edit/{ownBDraft}"));
        edit["Title"] = "Taken Over";
        edit["OrganizerId"] = organizerBId;
        edit["Status"] = "Cancelled";
        Assert.Equal(HttpStatusCode.NotFound, (await SendFormAsync(organizerB, $"/Events/Edit/{publishedA}", edit)).StatusCode);

        Assert.Equal(draftBefore, EventFields(await ReadEventAsync(database, draftA)));
        Assert.Equal(publishedBefore, EventFields(await ReadEventAsync(database, publishedA)));
    }

    // ---- Lesson 7: Registration HTTP and persistence tests ----

    private static async Task AssertFeedbackAsync(
        HttpResponseMessage response, string cssClass, string role, string expectedMessage)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        var pattern = $@"<p class=""{cssClass}"" role=""{role}"">(?<message>[\s\S]*?)</p>";
        var match = Regex.Match(html, pattern);
        Assert.True(match.Success, $"Expected a {role} message in the {cssClass} element.");
        Assert.Contains(expectedMessage, WebUtility.HtmlDecode(match.Groups["message"].Value));
    }

    [Fact]
    public async Task Register_ValidPost_PersistsAndConfirms()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, _) = await AccountsAsync(host);
        var categoryId = await CategoryAsync(database);
        var eventId = await EventAsync(database, categoryId, ownerId, "Successful Registration", EventStatus.Published);
        using var browser = Browser(host);
        await SignInAsync(browser, ParticipantEmail);
        var token = await FormTokenAsync(browser, $"/Events/Details/{eventId}");
        var fields = new Dictionary<string, string> { ["__RequestVerificationToken"] = token };
        var post = await SendFormAsync(browser, $"/Registrations/Register/{eventId}", fields);
        Assert.Equal($"/Events/Details/{eventId}", Location(post).AbsolutePath);
        var details = await browser.GetAsync($"/Events/Details/{eventId}");
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        var html = await details.Content.ReadAsStringAsync();
        await AssertFeedbackAsync(details, "status-message", "status", "Registration confirmed.");
        Assert.Matches(@"Current registrations</dt>\s*<dd>1</dd>", html);
        Assert.Matches(@"Remaining capacity</dt>\s*<dd>29</dd>", html);
        Assert.Contains("You already have a current Registration", html);
        await using var check = database.CreateContext();
        var participantId = await check.Users.Where(user => user.Email == ParticipantEmail)
            .Select(user => user.Id).SingleAsync();
        var registration = await check.Registrations
            .SingleAsync(row => row.UserId == participantId && row.EventId == eventId);
        Assert.Equal(FixedClock().GetLocalNow().DateTime, registration.CreatedAt);
        Assert.Equal(1, await check.Registrations.CountAsync(row => row.EventId == eventId));
    }

    [Fact]
    public async Task Register_DraftPost_ExplainsUnavailability()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, _) = await AccountsAsync(host);
        var categoryId = await CategoryAsync(database);
        var publishedId = await EventAsync(database, categoryId, ownerId, "Token Source", EventStatus.Published);
        var draftId = await EventAsync(database, categoryId, ownerId, "Private Draft", EventStatus.Draft);
        using var browser = Browser(host);
        await SignInAsync(browser, ParticipantEmail);
        var token = await FormTokenAsync(browser, $"/Events/Details/{publishedId}");
        var fields = new Dictionary<string, string> { ["__RequestVerificationToken"] = token };
        var post = await SendFormAsync(browser, $"/Registrations/Register/{draftId}", fields);
        Assert.Equal("/Events", Location(post).AbsolutePath);
        var catalog = await browser.GetAsync(Location(post).PathAndQuery);
        await AssertFeedbackAsync(catalog, "error-message", "alert", "Registration is unavailable for this Event.");
        var draftDetails = await browser.GetAsync($"/Events/Details/{draftId}");
        Assert.Equal(HttpStatusCode.NotFound, draftDetails.StatusCode);
        await using var check = database.CreateContext();
        Assert.Equal(0, await check.Registrations.CountAsync(row => row.EventId == draftId));
    }

    [Fact]
    public async Task Register_RequiresAuthenticationAndAntiforgery()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, _) = await AccountsAsync(host);
        var categoryId = await CategoryAsync(database);
        var eventId = await EventAsync(database, categoryId, ownerId, "Protected Registration", EventStatus.Published);
        using var anonymous = Browser(host);
        var anonymousPost = await anonymous.PostAsync($"/Registrations/Register/{eventId}",
            new FormUrlEncodedContent(new Dictionary<string, string>()));
        Assert.Equal("/Account/Login", Location(anonymousPost).AbsolutePath);
        using var participant = Browser(host);
        await SignInAsync(participant, ParticipantEmail);
        var noToken = await participant.PostAsync($"/Registrations/Register/{eventId}",
            new FormUrlEncodedContent(new Dictionary<string, string>()));
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);
        await using var check = database.CreateContext();
        Assert.Equal(0, await check.Registrations.CountAsync(r => r.EventId == eventId));
    }

    [Fact]
    public async Task OwnCancellation_DoesNotDeleteAnotherUsersRegistration()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, otherId) = await AccountsAsync(host);
        var categoryId = await CategoryAsync(database);
        var eventId = await EventAsync(database, categoryId, ownerId, "Cancellation Scope", EventStatus.Published);
        int ownId;
        int foreignId;
        await using (var setup = database.CreateContext())
        {
            var participantId = await setup.Users.Where(u => u.Email == ParticipantEmail).Select(u => u.Id).SingleAsync();
            var own = new Registration { UserId = participantId, EventId = eventId,
                CreatedAt = FixedClock().GetLocalNow().DateTime };
            var foreign = new Registration { UserId = otherId, EventId = eventId,
                CreatedAt = FixedClock().GetLocalNow().DateTime };
            setup.Registrations.AddRange(own, foreign);
            await setup.SaveChangesAsync();
            ownId = own.Id;
            foreignId = foreign.Id;
        }
        using var browser = Browser(host);
        await SignInAsync(browser, ParticipantEmail);
        var token = await FormTokenAsync(browser, "/Registrations/Mine");
        var fields = new Dictionary<string, string> { ["__RequestVerificationToken"] = token };
        var foreignPost = await SendFormAsync(browser, $"/Registrations/Cancel/{foreignId}", fields);
        Assert.Equal(HttpStatusCode.NotFound, foreignPost.StatusCode);
        await using (var check = database.CreateContext())
            Assert.Equal(2, await check.Registrations.CountAsync(r => r.EventId == eventId));
        var ownPost = await SendFormAsync(browser, $"/Registrations/Cancel/{ownId}", fields);
        Assert.Equal("/Registrations/Mine", Location(ownPost).AbsolutePath);
        var mine = await browser.GetAsync("/Registrations/Mine");
        await AssertFeedbackAsync(mine, "status-message", "status",
            "Your Registration was cancelled and the place is available again.");
        await using var verify = database.CreateContext();
        Assert.Equal(1, await verify.Registrations.CountAsync(r => r.EventId == eventId));
        Assert.True(await verify.Registrations.AnyAsync(r => r.Id == foreignId));
    }

    [Fact]
    public async Task PublishedCapacity_BelowCurrentCount_IsRejected()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, otherId) = await AccountsAsync(host);
        var categoryId = await CategoryAsync(database);
        var eventId = await EventAsync(database, categoryId, ownerId, "Capacity Floor", EventStatus.Published);
        await using (var setup = database.CreateContext())
        {
            var participantId = await setup.Users.Where(u => u.Email == ParticipantEmail).Select(u => u.Id).SingleAsync();
            setup.Registrations.AddRange(new Registration
                {
                    UserId = participantId, EventId = eventId, CreatedAt = FixedClock().GetLocalNow().DateTime
                },
                new Registration { UserId = otherId, EventId = eventId, CreatedAt = FixedClock().GetLocalNow().DateTime });
            await setup.SaveChangesAsync();
        }
        var before = EventFields(await ReadEventAsync(database, eventId));
        using var browser = Browser(host);
        await SignInAsync(browser, OwnerEmail);
        var fields = ValidFields(categoryId, await FormTokenAsync(browser, $"/Events/Edit/{eventId}"));
        fields["Capacity"] = "1";
        var response = await SendFormAsync(browser, $"/Events/Edit/{eventId}", fields);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Capacity cannot be lower", await response.Content.ReadAsStringAsync());
        Assert.Equal(before, EventFields(await ReadEventAsync(database, eventId)));
    }

    [Fact]
    public async Task DraftDelete_WithRegistration_IsRefused()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, _) = await AccountsAsync(host);
        var categoryId = await CategoryAsync(database);
        var eventId = await EventAsync(database, categoryId, ownerId, "Protected Draft", EventStatus.Draft);
        await using (var setup = database.CreateContext())
        {
            var participantId = await setup.Users.Where(u => u.Email == ParticipantEmail).Select(u => u.Id).SingleAsync();
            setup.Registrations.Add(new Registration { UserId = participantId, EventId = eventId,
                CreatedAt = FixedClock().GetLocalNow().DateTime });
            await setup.SaveChangesAsync();
        }
        using var browser = Browser(host);
        await SignInAsync(browser, OwnerEmail);
        var response = await CommandAsync(browser, $"/Events/DeleteConfirmed/{eventId}");
        Assert.Equal("/Events/Manage", Location(response).AbsolutePath);
        var manage = await browser.GetAsync("/Events/Manage");
        await AssertFeedbackAsync(manage, "error-message", "alert",
            "This Draft Event cannot be deleted while current Registrations exist.");
        await using var check = database.CreateContext();
        Assert.True(await check.Events.AnyAsync(e => e.Id == eventId));
        Assert.True(await check.Registrations.AnyAsync(r => r.EventId == eventId));
    }

    private static async Task<int> PrepareCapacityCompetitionAsync(
        IsolatedSqliteDatabase database, int categoryId, string ownerId, string existingUserId)
    {
        var eventId = await EventAsync(database, categoryId, ownerId, "Capacity Coordination", EventStatus.Published);
        await using var db = database.CreateContext();
        var eventItem = await db.Events.SingleAsync(item => item.Id == eventId);
        eventItem.Capacity = 2;
        db.Registrations.Add(new Registration
        {
            UserId = existingUserId, EventId = eventId, CreatedAt = FixedClock().GetLocalNow().DateTime
        });
        await db.SaveChangesAsync();
        return eventId;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RegisterAndCapacityEdit_OrderedWritesPreserveInvariant(bool registerFirst)
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, existingUserId) = await AccountsAsync(host);
        var categoryId = await CategoryAsync(database);
        var eventId = await PrepareCapacityCompetitionAsync(database, categoryId, ownerId, existingUserId);
        using var organizer = Browser(host);
        using var participant = Browser(host);
        await SignInAsync(organizer, OwnerEmail);
        await SignInAsync(participant, ParticipantEmail);
        var edit = ValidFields(categoryId, await FormTokenAsync(organizer, $"/Events/Edit/{eventId}"));
        edit["Capacity"] = "1";
        var token = await FormTokenAsync(participant, $"/Events/Details/{eventId}");
        var register = new Dictionary<string, string> { ["__RequestVerificationToken"] = token };
        if (registerFirst)
        {
            var registrationResponse = await SendFormAsync(participant, $"/Registrations/Register/{eventId}", register);
            Assert.Equal($"/Events/Details/{eventId}", Location(registrationResponse).AbsolutePath);
            var registrationDetails = await participant.GetAsync($"/Events/Details/{eventId}");
            await AssertFeedbackAsync(registrationDetails, "status-message", "status", "Registration confirmed.");
            var editResponse = await SendFormAsync(organizer, $"/Events/Edit/{eventId}", edit);
            Assert.Equal(HttpStatusCode.OK, editResponse.StatusCode);
            Assert.Contains("Capacity cannot be lower", await editResponse.Content.ReadAsStringAsync());
        }
        else
        {
            var editResponse = await SendFormAsync(organizer, $"/Events/Edit/{eventId}", edit);
            Assert.Equal("/Events/Manage", Location(editResponse).AbsolutePath);
            var registrationResponse = await SendFormAsync(participant, $"/Registrations/Register/{eventId}", register);
            Assert.Equal($"/Events/Details/{eventId}", Location(registrationResponse).AbsolutePath);
            var registrationDetails = await participant.GetAsync($"/Events/Details/{eventId}");
            await AssertFeedbackAsync(registrationDetails, "error-message", "alert", "No places are currently available.");
        }
        await using var check = database.CreateContext();
        var count = await check.Registrations.CountAsync(row => row.EventId == eventId);
        var capacity = await check.Events.Where(item => item.Id == eventId).Select(item => item.Capacity).SingleAsync();
        Assert.Equal(registerFirst ? 2 : 1, count);
        Assert.Equal(registerFirst ? 2 : 1, capacity);
    }

    [Fact]
    public async Task RegisterAndCapacityEdit_CompetingPostsPreserveInvariant()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, existingUserId) = await AccountsAsync(host);
        var categoryId = await CategoryAsync(database);
        var eventId = await PrepareCapacityCompetitionAsync(database, categoryId, ownerId, existingUserId);
        using var organizer = Browser(host);
        using var participant = Browser(host);
        await SignInAsync(organizer, OwnerEmail);
        await SignInAsync(participant, ParticipantEmail);
        var edit = ValidFields(categoryId, await FormTokenAsync(organizer, $"/Events/Edit/{eventId}"));
        edit["Capacity"] = "1";
        var token = await FormTokenAsync(participant, $"/Events/Details/{eventId}");
        var register = new Dictionary<string, string> { ["__RequestVerificationToken"] = token };
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<HttpResponseMessage> SubmitAsync(HttpClient browser, string route, Dictionary<string, string> fields)
        {
            await gate.Task;
            return await SendFormAsync(browser, route, fields);
        }
        var registrationTask = SubmitAsync(participant, $"/Registrations/Register/{eventId}", register);
        var editTask = SubmitAsync(organizer, $"/Events/Edit/{eventId}", edit);
        gate.SetResult(true);
        var responses = await Task.WhenAll(registrationTask, editTask);
        Assert.Equal($"/Events/Details/{eventId}", Location(responses[0]).AbsolutePath);
        await using var check = database.CreateContext();
        var count = await check.Registrations.CountAsync(row => row.EventId == eventId);
        var capacity = await check.Events.Where(item => item.Id == eventId).Select(item => item.Capacity).SingleAsync();
        Assert.True(count <= capacity);
        var registrationDetails = await participant.GetAsync($"/Events/Details/{eventId}");
        if (count == 2 && capacity == 2)
        {
            Assert.Equal(HttpStatusCode.OK, responses[1].StatusCode);
            Assert.Contains("Capacity cannot be lower", await responses[1].Content.ReadAsStringAsync());
            await AssertFeedbackAsync(registrationDetails, "status-message", "status", "Registration confirmed.");
        }
        else
        {
            Assert.Equal(1, count);
            Assert.Equal(1, capacity);
            Assert.Equal("/Events/Manage", Location(responses[1]).AbsolutePath);
            await AssertFeedbackAsync(registrationDetails, "error-message", "alert", "No places are currently available.");
        }
    }

    // Exercise: analyze an exact-start boundary (Cancel path).
    [Fact]
    public async Task ExactStart_OwnCancellation_IsRefusedAndRowRemains()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        var clock = FixedClock();
        using var host = CreateHost(database, clock);
        var (ownerId, _) = await AccountsAsync(host);
        var categoryId = await CategoryAsync(database);
        var eventId = await EventAsync(database, categoryId, ownerId, "Exact Start Cancellation", EventStatus.Published);
        int registrationId;
        await using (var setup = database.CreateContext())
        {
            var participantId = await setup.Users.Where(u => u.Email == ParticipantEmail).Select(u => u.Id).SingleAsync();
            var own = new Registration { UserId = participantId, EventId = eventId,
                CreatedAt = clock.GetLocalNow().DateTime.AddDays(-1) };
            setup.Registrations.Add(own);
            await setup.SaveChangesAsync();
            registrationId = own.Id;
        }
        await SetStartAsync(database, eventId, clock.GetLocalNow().DateTime);
        using var browser = Browser(host);
        await SignInAsync(browser, ParticipantEmail);
        var token = await FormTokenAsync(browser, "/Registrations/Mine");
        var fields = new Dictionary<string, string> { ["__RequestVerificationToken"] = token };
        var post = await SendFormAsync(browser, $"/Registrations/Cancel/{registrationId}", fields);
        Assert.Equal("/Registrations/Mine", Location(post).AbsolutePath);
        var mine = await browser.GetAsync("/Registrations/Mine");
        await AssertFeedbackAsync(mine, "error-message", "alert",
            "A Registration can be cancelled only before the Event begins.");
        await using var verify = database.CreateContext();
        Assert.True(await verify.Registrations.AnyAsync(r => r.Id == registrationId));
    }

    // ---- Lesson 8: Organizer oversight and Administrator workflows ----

    private static async Task GrantAdministratorAsync(WebApplicationFactory<Program> host, string email)
    {
        using var scope = host.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var adminRole = await roles.FindByNameAsync(RoleNames.Administrator);

        if (adminRole is null)
        {
            var created = await roles.CreateAsync(new IdentityRole(RoleNames.Administrator));
            Assert.True(created.Succeeded);
        }

        var user = await users.FindByEmailAsync(email);
        Assert.NotNull(user);
        var assigned = await users.AddToRoleAsync(user!, RoleNames.Administrator);
        Assert.True(assigned.Succeeded);
    }

    [Fact]
    public async Task OrganizerOversight_OwnerForeignAndDualRoleScopesAreEnforced()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, otherId) = await AccountsAsync(host);
        var categoryId = await CategoryAsync(database);
        var ownedId = await EventAsync(database, categoryId, ownerId, "Owned Oversight", EventStatus.Published);
        var foreignId = await EventAsync(database, categoryId, otherId, "Foreign Oversight", EventStatus.Published);

        await using (var arrange = database.CreateContext())
        {
            var participantId = await arrange.Users.Where(user => user.Email == ParticipantEmail)
                .Select(user => user.Id).SingleAsync();
            arrange.Registrations.Add(new Registration
            {
                UserId = participantId, EventId = foreignId, CreatedAt = FixedClock().GetLocalNow().DateTime
            });
            await arrange.SaveChangesAsync();
        }

        using var owner = Browser(host);
        await SignInAsync(owner, OwnerEmail);
        var owned = await owner.GetAsync($"/Events/Registrations/{ownedId}");
        Assert.Equal(HttpStatusCode.OK, owned.StatusCode);

        var foreign = await owner.GetAsync($"/Events/Registrations/{foreignId}");
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.DoesNotContain(ParticipantEmail, await foreign.Content.ReadAsStringAsync());

        using var participant = Browser(host);
        await SignInAsync(participant, ParticipantEmail);
        var denied = await participant.GetAsync($"/Events/Registrations/{foreignId}");
        Assert.Equal("/Account/AccessDenied", Location(denied).AbsolutePath);

        await GrantAdministratorAsync(host, OwnerEmail);
        using var dualRole = Browser(host);
        await SignInAsync(dualRole, OwnerEmail);
        var allowed = await dualRole.GetAsync($"/Events/Registrations/{foreignId}");
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        var html = await allowed.Content.ReadAsStringAsync();
        Assert.Contains(ParticipantEmail, html);
        Assert.Contains("Current registrations", html);
    }

    [Theory]
    [InlineData("/Admin")]
    [InlineData("/Admin/Events")]
    [InlineData("/AdminUsers")]
    [InlineData("/AdminCategories")]
    public async Task AdminRoutes_RequireAdministrator(string path)
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        await AccountsAsync(host);
        using var participant = Browser(host);
        await SignInAsync(participant, ParticipantEmail);

        var response = await participant.GetAsync(path);
        Assert.Equal("/Account/AccessDenied", Location(response).AbsolutePath);
    }

    [Fact]
    public async Task AdminCancel_FuturePublishedOtherOwnersEvent_RetainsOrganizerId()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, otherId) = await AccountsAsync(host);
        await GrantAdministratorAsync(host, OwnerEmail);
        var categoryId = await CategoryAsync(database);
        var eventId = await EventAsync(database, categoryId, otherId, "Other Owner Published", EventStatus.Published);

        using var admin = Browser(host);
        await SignInAsync(admin, OwnerEmail);
        var token = await FormTokenAsync(admin, "/Admin/Events");
        var fields = new Dictionary<string, string> { ["__RequestVerificationToken"] = token };
        var post = await SendFormAsync(admin, $"/Admin/CancelEvent/{eventId}", fields);
        Assert.Equal("/Admin/Events", Location(post).AbsolutePath);

        await using var verify = database.CreateContext();
        var eventItem = await verify.Events.AsNoTracking().SingleAsync(item => item.Id == eventId);
        Assert.Equal(EventStatus.Cancelled, eventItem.Status);
        Assert.Equal(otherId, eventItem.OrganizerId);
    }

    [Fact]
    public async Task AdminCancel_MissingAntiforgeryTokenIsRejected()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (_, otherId) = await AccountsAsync(host);
        await GrantAdministratorAsync(host, OwnerEmail);
        var categoryId = await CategoryAsync(database);
        var eventId = await EventAsync(database, categoryId, otherId, "Token Protected", EventStatus.Published);

        using var admin = Browser(host);
        await SignInAsync(admin, OwnerEmail);
        var fields = new Dictionary<string, string>();
        var refused = await SendFormAsync(admin, $"/Admin/CancelEvent/{eventId}", fields);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);

        var saved = await ReadEventAsync(database, eventId);
        Assert.Equal(EventStatus.Published, saved.Status);
        Assert.Equal(otherId, saved.OrganizerId);
    }

    [Theory]
    [InlineData("draft")]
    [InlineData("cancelled")]
    [InlineData("at-start")]
    [InlineData("past-start")]
    public async Task AdminCancel_RejectsInvalidStateAndTime(string kind)
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        var clock = FixedClock();
        using var host = CreateHost(database, clock);
        var (_, otherId) = await AccountsAsync(host);
        await GrantAdministratorAsync(host, OwnerEmail);
        var categoryId = await CategoryAsync(database);
        var status = kind == "draft" ? EventStatus.Draft : kind == "cancelled" ? EventStatus.Cancelled : EventStatus.Published;
        var id = await EventAsync(database, categoryId, otherId, "Ineligible Admin Cancellation", status);
        var sourceId = await EventAsync(database, categoryId, otherId, "Eligible Token Source", EventStatus.Published);
        if (kind is "at-start" or "past-start")
        {
            var start = clock.GetLocalNow().DateTime;
            await SetStartAsync(database, id, kind == "at-start" ? start : start.AddMinutes(-1));
        }

        using var admin = Browser(host);
        await SignInAsync(admin, OwnerEmail);
        var token = await FormTokenAsync(admin, "/Admin/Events");
        var fields = new Dictionary<string, string> { ["__RequestVerificationToken"] = token };
        var response = await SendFormAsync(admin, $"/Admin/CancelEvent/{id}", fields);
        Assert.Equal("/Admin/Events", Location(response).AbsolutePath);

        var saved = await ReadEventAsync(database, id);
        Assert.Equal(status, saved.Status);
        Assert.Equal(otherId, saved.OrganizerId);
        Assert.Equal(EventStatus.Published, (await ReadEventAsync(database, sourceId)).Status);
        var followUp = await admin.GetAsync("/Admin/Events");
        var expectedRefusal = kind is "draft" or "cancelled" ? "Only a Published Event can be cancelled."
            : "A Published Event can be cancelled only before it starts.";
        var feedback = await followUp.Content.ReadAsStringAsync();
        Assert.Contains("role=\"alert\"", feedback);
        Assert.Contains(expectedRefusal, feedback);
    }

    [Fact]
    public async Task OrganizerRole_GrantAndRemoveChangeMembershipOnly()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        await AccountsAsync(host);
        await GrantAdministratorAsync(host, OwnerEmail);
        var categoryId = await CategoryAsync(database);

        string participantId;
        string originalDisplayName;
        using (var scope = host.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var target = await users.FindByEmailAsync(ParticipantEmail);
            Assert.NotNull(target);
            participantId = target!.Id;
            originalDisplayName = target.DisplayName;
            Assert.False(await users.IsInRoleAsync(target, RoleNames.Administrator));
        }

        using var admin = Browser(host);
        await SignInAsync(admin, OwnerEmail);
        var token = await FormTokenAsync(admin, "/AdminUsers");
        var fields = new Dictionary<string, string> { ["__RequestVerificationToken"] = token };
        var grant = await SendFormAsync(admin, $"/AdminUsers/GrantOrganizer/{participantId}", fields);
        Assert.Equal("/AdminUsers", Location(grant).AbsolutePath);
        var ownedId = await EventAsync(database, categoryId, participantId, "Stable Ownership", EventStatus.Draft);

        using var promoted = Browser(host);
        await SignInAsync(promoted, ParticipantEmail);
        Assert.Equal(HttpStatusCode.OK, (await promoted.GetAsync("/Events/Manage")).StatusCode);

        var remove = await SendFormAsync(admin, $"/AdminUsers/RemoveOrganizer/{participantId}", fields);
        Assert.Equal("/AdminUsers", Location(remove).AbsolutePath);
        using var demoted = Browser(host);
        await SignInAsync(demoted, ParticipantEmail);
        Assert.Equal("/Account/AccessDenied", Location(await demoted.GetAsync("/Events/Manage")).AbsolutePath);

        using var verification = host.Services.CreateScope();
        var manager = verification.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var participant = await manager.FindByIdAsync(participantId);
        Assert.NotNull(participant);
        Assert.False(await manager.IsInRoleAsync(participant!, RoleNames.Organizer));
        Assert.False(await manager.IsInRoleAsync(participant!, RoleNames.Administrator));
        Assert.Equal(originalDisplayName, participant!.DisplayName);
        Assert.Equal(ParticipantEmail, participant.Email);
        var actingAdmin = await manager.FindByEmailAsync(OwnerEmail);
        Assert.NotNull(actingAdmin);
        Assert.True(await manager.IsInRoleAsync(actingAdmin!, RoleNames.Administrator));
        Assert.Equal(participantId, (await ReadEventAsync(database, ownedId)).OrganizerId);
    }

    [Fact]
    public async Task Categories_CaseVariantNamesConflict()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        await AccountsAsync(host);
        await GrantAdministratorAsync(host, OwnerEmail);
        var academicId = await CategoryAsync(database);

        using var admin = Browser(host);
        await SignInAsync(admin, OwnerEmail);
        var token = await FormTokenAsync(admin, "/AdminCategories/Create");
        var fields = new Dictionary<string, string>
        {
            ["Name"] = "Music",
            ["__RequestVerificationToken"] = token
        };
        var created = await SendFormAsync(admin, "/AdminCategories/Create", fields);
        Assert.Equal("/AdminCategories", Location(created).AbsolutePath);

        fields["Name"] = "music";
        var duplicate = await SendFormAsync(admin, "/AdminCategories/Create", fields);
        Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);
        Assert.Contains("already exists", await duplicate.Content.ReadAsStringAsync());

        fields["Name"] = "MUSIC";
        var editConflict = await SendFormAsync(admin, $"/AdminCategories/Edit/{academicId}", fields);
        Assert.Equal(HttpStatusCode.OK, editConflict.StatusCode);
        Assert.Contains("already exists", await editConflict.Content.ReadAsStringAsync());

        fields["Name"] = "Academic";
        var sameName = await SendFormAsync(admin, $"/AdminCategories/Edit/{academicId}", fields);
        Assert.Equal("/AdminCategories", Location(sameName).AbsolutePath);
        await using var verify = database.CreateContext();
        var names = await verify.Categories.AsNoTracking().Select(category => category.Name).ToListAsync();
        Assert.Equal(1, names.Count(name => name.Equals("Music", StringComparison.OrdinalIgnoreCase)));
        Assert.Contains("Academic", names);
    }

    [Fact]
    public async Task CategoryDatabase_UniqueIndexRejectsCaseVariants()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        await using var db = database.CreateContext();
        db.Categories.Add(new Category { Name = "Design" });
        await db.SaveChangesAsync();

        db.Categories.Add(new Category { Name = "design" });
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        // SQLite: SQLITE_CONSTRAINT_UNIQUE (19/2067); the message names the column, not IX_Categories_Name.
        var sqlError = Assert.IsType<Microsoft.Data.Sqlite.SqliteException>(exception.InnerException);
        Assert.Equal(19, sqlError.SqliteErrorCode);
        Assert.Equal(2067, sqlError.SqliteExtendedErrorCode);
        Assert.Contains("Categories.Name", sqlError.Message, StringComparison.OrdinalIgnoreCase);

        await using var verification = database.CreateContext();
        var saved = await verification.Categories.AsNoTracking().Where(category => category.Name == "Design")
            .Select(category => category.Name).ToListAsync();
        Assert.Single(saved);
        Assert.Equal("Design", saved[0]);
    }

    [Fact]
    public async Task CategoryDelete_ReferencedRefusedAndUnusedSucceeds()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, _) = await AccountsAsync(host);
        await GrantAdministratorAsync(host, OwnerEmail);
        var referencedId = await CategoryAsync(database);
        var eventId = await EventAsync(database, referencedId, ownerId, "Keep Event", EventStatus.Draft);
        int unusedId;
        await using (var arrange = database.CreateContext())
        {
            var unused = new Category { Name = "Unused Seminar" };
            arrange.Categories.Add(unused);
            await arrange.SaveChangesAsync();
            unusedId = unused.Id;
        }

        using var admin = Browser(host);
        await SignInAsync(admin, OwnerEmail);
        var token = await FormTokenAsync(admin, "/AdminCategories/Create");
        var fields = new Dictionary<string, string> { ["__RequestVerificationToken"] = token };
        var refused = await SendFormAsync(admin, $"/AdminCategories/DeleteConfirmed/{referencedId}", fields);
        Assert.Equal("/AdminCategories", Location(refused).AbsolutePath);
        var feedbackResponse = await admin.GetAsync("/AdminCategories");
        Assert.Equal(HttpStatusCode.OK, feedbackResponse.StatusCode);
        var feedbackHtml = await feedbackResponse.Content.ReadAsStringAsync();
        Assert.Contains("This Category is in use and cannot be deleted.", feedbackHtml);

        await using (var verify = database.CreateContext())
        {
            Assert.True(await verify.Categories.AnyAsync(category => category.Id == referencedId));
            Assert.True(await verify.Events.AnyAsync(item => item.Id == eventId && item.CategoryId == referencedId));
        }

        var deleted = await SendFormAsync(admin, $"/AdminCategories/DeleteConfirmed/{unusedId}", fields);
        Assert.Equal("/AdminCategories", Location(deleted).AbsolutePath);
        await using var final = database.CreateContext();
        Assert.False(await final.Categories.AnyAsync(category => category.Id == unusedId));
    }

    // Rendered links agree with each principal's independent roles and with direct-route authorization.
    [Fact]
    public async Task RegistrationLinks_ReflectIndependentRolesAndOwnerScope()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, otherId) = await AccountsAsync(host);
        var categoryId = await CategoryAsync(database);
        var draft = await EventAsync(database, categoryId, otherId, "Organizer Draft", EventStatus.Draft);
        var published = await EventAsync(database, categoryId, otherId, "Organizer Published", EventStatus.Published);
        var cancelled = await EventAsync(database, categoryId, otherId, "Organizer Cancelled", EventStatus.Cancelled);
        var foreign = await EventAsync(database, categoryId, ownerId, "Dual Role Owned", EventStatus.Published);
        await using (var arrange = database.CreateContext())
        {
            var participantId = await arrange.Users.Where(u => u.Email == ParticipantEmail).Select(u => u.Id).SingleAsync();
            arrange.Registrations.Add(new Registration { UserId = participantId, EventId = foreign,
                CreatedAt = FixedClock().GetLocalNow().DateTime });
            await arrange.SaveChangesAsync();
        }
        await GrantAdministratorAsync(host, OwnerEmail);       // dual-role Organizer + Administrator
        await GrantAdministratorAsync(host, ParticipantEmail); // Administrator-only

        // Organizer-only: owned Draft/Published/Cancelled cards link to allowed pages; foreign ID is refused.
        using var organizer = Browser(host);
        await SignInAsync(organizer, OtherEmail);
        var manage = await (await organizer.GetAsync("/Events/Manage")).Content.ReadAsStringAsync();
        foreach (var id in new[] { draft, published, cancelled })
        {
            Assert.Contains($"href=\"/Events/Registrations/{id}\"", manage);
            Assert.Equal(HttpStatusCode.OK, (await organizer.GetAsync($"/Events/Registrations/{id}")).StatusCode);
        }
        var refused = await organizer.GetAsync($"/Events/Registrations/{foreign}");
        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
        Assert.DoesNotContain(ParticipantEmail, await refused.Content.ReadAsStringAsync());

        // Administrator-only: oversight lists Events but no Registration links; the route is role-denied.
        using var adminOnly = Browser(host);
        await SignInAsync(adminOnly, ParticipantEmail);
        var adminOnlyList = await adminOnly.GetAsync("/Admin/Events");
        Assert.Equal(HttpStatusCode.OK, adminOnlyList.StatusCode);
        var adminOnlyHtml = await adminOnlyList.Content.ReadAsStringAsync();
        Assert.Contains("Organizer Published", adminOnlyHtml);
        Assert.DoesNotContain("/Events/Registrations/", adminOnlyHtml);
        Assert.Equal("/Account/AccessDenied",
            Location(await adminOnly.GetAsync($"/Events/Registrations/{published}")).AbsolutePath);

        // Dual-role: every card links to Registrations and each destination is allowed, including foreign owners.
        using var dualRole = Browser(host);
        await SignInAsync(dualRole, OwnerEmail);
        var dualHtml = await (await dualRole.GetAsync("/Admin/Events")).Content.ReadAsStringAsync();
        foreach (var id in new[] { draft, published, cancelled, foreign })
        {
            Assert.Contains($"href=\"/Events/Registrations/{id}\"", dualHtml);
            Assert.Equal(HttpStatusCode.OK, (await dualRole.GetAsync($"/Events/Registrations/{id}")).StatusCode);
        }
    }

    private static int CardCount(string html) => Regex.Matches(html, "<article class=\"management-card\">").Count;

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(11)]
    public async Task AdminEvents_EmptyAndFirstPageBoundaries_AreExplicit(int eventCount)
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, _) = await AccountsAsync(host);
        await GrantAdministratorAsync(host, ParticipantEmail);
        var categoryId = await CategoryAsync(database);
        for (var i = 1; i <= eventCount; i++)
            await EventAsync(database, categoryId, ownerId, $"Boundary Event {i:00}", EventStatus.Published);

        using var admin = Browser(host);
        await SignInAsync(admin, ParticipantEmail);
        var response = await admin.GetAsync("/Admin/Events");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Equal(Math.Min(eventCount, 10), CardCount(html));

        if (eventCount == 0)
        {
            Assert.Contains("No Events have been created.", html);
            Assert.DoesNotContain("Showing", html);
            Assert.DoesNotContain("Page 1 of", html);
            Assert.DoesNotContain("Administrator Event pages", html);
            return;
        }

        var totalPages = (int)Math.Ceiling(eventCount / 10.0);
        Assert.Matches($@"Showing 1.{Math.Min(eventCount, 10)} of {eventCount} Events\.", html);
        Assert.Contains($"Page 1 of {totalPages}", html);
        if (eventCount == 11)
        {
            Assert.Contains("rel=\"next\"", html);
            Assert.Contains("href=\"/Admin/Events?page=2&amp;pageSize=10\"", html);
        }
        else
        {
            Assert.DoesNotContain("Administrator Event pages", html);
            Assert.DoesNotContain("rel=\"next\"", html);
        }
    }

    [Fact]
    public async Task AdminEvents_PaginatesAcrossAllOwnersAndStatuses_WithStablePageState()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, otherId) = await AccountsAsync(host);
        await GrantAdministratorAsync(host, ParticipantEmail);
        var categoryId = await CategoryAsync(database);
        var ids = new List<int>();
        var statuses = new[] { EventStatus.Draft, EventStatus.Published, EventStatus.Cancelled };
        for (var i = 1; i <= 57; i++) // identical starts: ordering falls back to Event ID
            ids.Add(await EventAsync(database, categoryId, i % 2 == 0 ? ownerId : otherId,
                $"Oversight Event {i:00}", statuses[i % 3]));

        using var admin = Browser(host);
        await SignInAsync(admin, ParticipantEmail);
        async Task<string> Page(string query)
        {
            var response = await admin.GetAsync($"/Admin/Events{query}");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return await response.Content.ReadAsStringAsync();
        }
        IReadOnlyList<int> Numbers(string html) => Regex.Matches(html, @"<h2>Oversight Event (\d+)</h2>")
            .Select(match => int.Parse(match.Groups[1].Value)).ToList();

        var first = await Page("");
        Assert.Equal(Enumerable.Range(1, 10), Numbers(first));
        Assert.Matches(@"Showing 1.10 of 57 Events\.", first);
        Assert.Contains("Page 1 of 6", first);
        Assert.Contains(">Draft<", first);
        Assert.Contains(">Published<", first);
        Assert.Contains(">Cancelled<", first);
        Assert.Contains(OwnerEmail, first);
        Assert.Contains(OtherEmail, first);

        var size25 = await Page("?page=2&pageSize=25");
        Assert.Equal(Enumerable.Range(26, 25), Numbers(size25));
        Assert.Contains("value=\"25\" selected", size25);
        Assert.Contains("href=\"/Admin/Events?page=3&amp;pageSize=25\"", size25);
        Assert.Contains("href=\"/Admin/Events?page=1&amp;pageSize=25\"", size25);

        var size50 = await Page("?page=2&pageSize=50");
        Assert.Equal(Enumerable.Range(51, 7), Numbers(size50));
        Assert.Matches(@"Showing 51.57 of 57 Events\.", size50);

        var beyond = await Page("?page=999&pageSize=25");
        Assert.Contains("Page 3 of 3", beyond);
        Assert.Equal(Enumerable.Range(51, 7), Numbers(beyond));
        Assert.Equal(Enumerable.Range(1, 10), Numbers(await Page("?page=0")));
        Assert.Equal(Enumerable.Range(1, 10), Numbers(await Page("?page=abc")));

        foreach (var invalid in new[] { "7", "0", "abc" })
        {
            var bad = await admin.GetAsync($"/Admin/Events?pageSize={invalid}");
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
            Assert.Contains("Choose a page size of 10, 25, or 50.", await bad.Content.ReadAsStringAsync());
        }

        // Cancel a future Published Event shown on page 2 (size 25) and keep the page state.
        var target = ids[27]; // Oversight Event 28 → Published
        Assert.Contains($"action=\"/Admin/CancelEvent/{target}?page=2&amp;pageSize=25\"", size25);
        var token = await FormTokenAsync(admin, "/Admin/Events?page=2&pageSize=25");
        var post = await SendFormAsync(admin, $"/Admin/CancelEvent/{target}?page=2&pageSize=25",
            new Dictionary<string, string> { ["__RequestVerificationToken"] = token });
        Assert.Equal("/Admin/Events?page=2&pageSize=25", Location(post).PathAndQuery);
        var after = await Page("?page=2&pageSize=25");
        Assert.Contains("Oversight Event 28 was cancelled by an Administrator.", after);
        var saved = await ReadEventAsync(database, target);
        Assert.Equal(EventStatus.Cancelled, saved.Status);
        Assert.Equal(ownerId, saved.OrganizerId);
    }

    // Exercise: Administrator Event oversight shows the current Registration count from persisted rows.
    [Fact]
    public async Task AdminEvents_ShowCurrentRegistrationCount_AndStayAdministratorOnly()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, otherId) = await AccountsAsync(host);
        await GrantAdministratorAsync(host, OwnerEmail);
        var categoryId = await CategoryAsync(database);
        var counted = await EventAsync(database, categoryId, otherId, "Counted Event", EventStatus.Published);
        await EventAsync(database, categoryId, ownerId, "Empty Event", EventStatus.Published);
        await using (var arrange = database.CreateContext())
        {
            var participantId = await arrange.Users.Where(u => u.Email == ParticipantEmail).Select(u => u.Id).SingleAsync();
            arrange.Registrations.AddRange(
                new Registration { UserId = participantId, EventId = counted, CreatedAt = FixedClock().GetLocalNow().DateTime },
                new Registration { UserId = ownerId, EventId = counted, CreatedAt = FixedClock().GetLocalNow().DateTime });
            await arrange.SaveChangesAsync();
        }

        using var admin = Browser(host);
        await SignInAsync(admin, OwnerEmail);
        var html = await (await admin.GetAsync("/Admin/Events")).Content.ReadAsStringAsync();
        await using var verify = database.CreateContext();
        var persisted = await verify.Registrations.CountAsync(r => r.EventId == counted);
        Assert.Equal(2, persisted);
        Assert.Matches($@"<h2>Counted Event</h2>[\s\S]*?Current registrations</dt><dd>{persisted}</dd>", html);
        Assert.Matches(@"<h2>Empty Event</h2>[\s\S]*?Current registrations</dt><dd>0</dd>", html);

        using var participant = Browser(host);
        await SignInAsync(participant, ParticipantEmail);
        Assert.Equal("/Account/AccessDenied", Location(await participant.GetAsync("/Admin/Events")).AbsolutePath);
    }

    // Exercise: dual-role exception with two participants; ordinary Organizer refusal reveals nothing.
    [Fact]
    public async Task DualRole_SeesEveryParticipantContact_OrdinaryOrganizerStillRefused()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, _) = await AccountsAsync(host);
        var categoryId = await CategoryAsync(database);
        var eventId = await EventAsync(database, categoryId, ownerId, "Two Participant Event", EventStatus.Published);
        const string secondEmail = "second.participant@example.test";
        using (var scope = host.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True((await users.CreateAsync(new ApplicationUser
                { UserName = secondEmail, Email = secondEmail, DisplayName = "Second Participant" }, Password)).Succeeded);
        }
        await using (var arrange = database.CreateContext())
        {
            var first = await arrange.Users.Where(u => u.Email == ParticipantEmail).Select(u => u.Id).SingleAsync();
            var second = await arrange.Users.Where(u => u.Email == secondEmail).Select(u => u.Id).SingleAsync();
            var at = FixedClock().GetLocalNow().DateTime;
            arrange.Registrations.AddRange(new Registration { UserId = first, EventId = eventId, CreatedAt = at.AddMinutes(-10) },
                new Registration { UserId = second, EventId = eventId, CreatedAt = at });
            await arrange.SaveChangesAsync();
        }

        using var ordinary = Browser(host);
        await SignInAsync(ordinary, OtherEmail);
        var refused = await ordinary.GetAsync($"/Events/Registrations/{eventId}");
        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
        var refusedHtml = await refused.Content.ReadAsStringAsync();
        Assert.DoesNotContain(ParticipantEmail, refusedHtml);
        Assert.DoesNotContain(secondEmail, refusedHtml);
        Assert.DoesNotContain("Second Participant", refusedHtml);

        await GrantAdministratorAsync(host, OtherEmail);
        using var dualRole = Browser(host);
        await SignInAsync(dualRole, OtherEmail);
        var allowed = await dualRole.GetAsync($"/Events/Registrations/{eventId}");
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        var html = await allowed.Content.ReadAsStringAsync();
        Assert.Matches(@"Capacity</dt>\s*<dd>30</dd>", html);
        Assert.Matches(@"Current registrations</dt>\s*<dd>2</dd>", html);
        Assert.Matches(@"Remaining capacity</dt>\s*<dd>28</dd>", html);
        Assert.Matches($@"<h3>{ParticipantEmail}</h3>[\s\S]*?{Regex.Escape(ParticipantEmail)}[\s\S]*?<h3>Second Participant</h3>[\s\S]*?{Regex.Escape(secondEmail)}", html);
    }

    // Exercise: Category input boundaries and normalization through the protected Create form.
    [Theory]
    [InlineData("whitespace")]
    [InlineData("too-long")]
    [InlineData("surrounding-spaces")]
    public async Task CategoryCreate_InputBoundariesAndNormalization(string kind)
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        await AccountsAsync(host);
        await GrantAdministratorAsync(host, OwnerEmail);
        await CategoryAsync(database);
        using var admin = Browser(host);
        await SignInAsync(admin, OwnerEmail);
        var name = kind switch
        {
            "whitespace" => "   ",
            "too-long" => new string('a', 101),
            _ => "  Robotics Club  "
        };
        var fields = new Dictionary<string, string>
        {
            ["Name"] = name,
            ["__RequestVerificationToken"] = await FormTokenAsync(admin, "/AdminCategories/Create")
        };
        var response = await SendFormAsync(admin, "/AdminCategories/Create", fields);

        await using var verify = database.CreateContext();
        var names = await verify.Categories.AsNoTracking().Select(c => c.Name).ToListAsync();
        if (kind == "surrounding-spaces")
        {
            Assert.Equal("/AdminCategories", Location(response).AbsolutePath);
            Assert.Contains("Robotics Club", names);
            Assert.Equal(2, names.Count);
            return;
        }

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains(kind == "whitespace" ? "The Category name field is required."
            : "The field Category name must be a string with a maximum length of 100.", html);
        Assert.Equal(new[] { "Academic" }, names);
    }

    // Exercise: in-use deletion never damages the referenced Event; an unused Category follows GET → POST.
    [Fact]
    public async Task CategoryDeletion_EvidenceRecord_ReferencedEventUnchanged()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, _) = await AccountsAsync(host);
        await GrantAdministratorAsync(host, OwnerEmail);
        var referencedId = await CategoryAsync(database);
        var eventId = await EventAsync(database, referencedId, ownerId, "Referencing Event", EventStatus.Published);
        int unusedId;
        await using (var arrange = database.CreateContext())
        {
            var unused = new Category { Name = "Unused Workshop" };
            arrange.Categories.Add(unused);
            await arrange.SaveChangesAsync();
            unusedId = unused.Id;
        }
        var before = EventFields(await ReadEventAsync(database, eventId));

        using var admin = Browser(host);
        await SignInAsync(admin, OwnerEmail);
        var confirm = await admin.GetAsync($"/AdminCategories/Delete/{referencedId}");
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
        var confirmHtml = await confirm.Content.ReadAsStringAsync();
        Assert.Contains("currently used by one", confirmHtml);
        Assert.DoesNotContain("Permanently Delete Category", confirmHtml);
        Assert.Equal(before, EventFields(await ReadEventAsync(database, eventId)));

        var token = await FormTokenAsync(admin, "/AdminCategories");
        var direct = await SendFormAsync(admin, $"/AdminCategories/DeleteConfirmed/{referencedId}",
            new Dictionary<string, string> { ["__RequestVerificationToken"] = token });
        Assert.Equal("/AdminCategories", Location(direct).AbsolutePath);
        await using (var check = database.CreateContext())
            Assert.True(await check.Categories.AnyAsync(c => c.Id == referencedId));
        Assert.Equal(before, EventFields(await ReadEventAsync(database, eventId)));

        var unusedToken = await FormTokenAsync(admin, $"/AdminCategories/Delete/{unusedId}");
        var removed = await SendFormAsync(admin, $"/AdminCategories/DeleteConfirmed/{unusedId}",
            new Dictionary<string, string> { ["__RequestVerificationToken"] = unusedToken });
        Assert.Equal("/AdminCategories", Location(removed).AbsolutePath);
        await using var final = database.CreateContext();
        Assert.False(await final.Categories.AnyAsync(c => c.Id == unusedId));
        Assert.True(await final.Categories.AnyAsync(c => c.Id == referencedId));
        Assert.Equal(before, EventFields(await ReadEventAsync(database, eventId)));
    }
}
