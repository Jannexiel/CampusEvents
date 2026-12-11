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

/// <summary>
/// Lesson 10: the real HTTP application (controllers, Identity, anti-forgery) on the SQL Server provider
/// (Database:Provider=SqlServer), the configuration the deployed Azure application uses. Skipped unless
/// CEMS_TEST_SQLSERVER names a disposable SQL Server instance.
/// </summary>
public class SqlServerHttpTests
{
    private const string Password = "CampusTestPassword1!";

    private static FakeTimeProvider Clock()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 4, 15, 16, 0, 0, TimeSpan.Zero));
        clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("CEMS-SqlServer-UTC-4", TimeSpan.FromHours(-4), "UTC-04", "UTC-04"));
        return clock;
    }

    private static WebApplicationFactory<Program> Host(IsolatedSqlServerDatabase database, TimeProvider clock) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Database:Provider", "SqlServer");
            builder.UseSetting("ConnectionStrings:DefaultConnection", database.ConnectionString);
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton(clock);
            });
        });

    private static HttpClient Browser(WebApplicationFactory<Program> host) =>
        host.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost")
        });

    private static async Task<string> TokenAsync(HttpClient browser, string path)
    {
        var html = await (await browser.GetAsync(path)).Content.ReadAsStringAsync();
        var match = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        Assert.True(match.Success, $"Expected an antiforgery token on {path}.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient browser, string formPath, string action,
        Dictionary<string, string>? fields = null)
    {
        var form = fields ?? new Dictionary<string, string>();
        form["__RequestVerificationToken"] = await TokenAsync(browser, formPath);
        return await browser.PostAsync(action, new FormUrlEncodedContent(form));
    }

    private static async Task<string> AccountAsync(WebApplicationFactory<Program> host, string email, string? role)
    {
        using var scope = host.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        if (role is not null && !await roles.RoleExistsAsync(role))
        {
            Assert.True((await roles.CreateAsync(new IdentityRole(role))).Succeeded);
        }

        var user = new ApplicationUser { UserName = email, Email = email, DisplayName = email };
        Assert.True((await users.CreateAsync(user, Password)).Succeeded);
        if (role is not null)
        {
            Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
        }

        return user.Id;
    }

    private static async Task SignInAsync(HttpClient browser, string email)
    {
        var response = await PostAsync(browser, "/Account/Login", "/Account/Login", new Dictionary<string, string>
        {
            ["Email"] = email,
            ["Password"] = Password,
            ["ReturnUrl"] = "/Events"
        });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    [SqlServerFact]
    public async Task AdministratorCategories_CreateDuplicateAndInUseDelete_OnSqlServer()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        using var host = Host(database, Clock());
        var organizerId = await AccountAsync(host, "organizer@example.test", RoleNames.Organizer);
        await AccountAsync(host, "admin@example.test", RoleNames.Administrator);
        var admin = Browser(host);
        await SignInAsync(admin, "admin@example.test");

        var created = await PostAsync(admin, "/AdminCategories/Create", "/AdminCategories/Create",
            new Dictionary<string, string> { ["Name"] = "Academic" });
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);

        var duplicate = await PostAsync(admin, "/AdminCategories/Create", "/AdminCategories/Create",
            new Dictionary<string, string> { ["Name"] = "ACADEMIC" });
        Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);
        Assert.Contains("A Category with this name already exists.", await duplicate.Content.ReadAsStringAsync());

        int categoryId;
        await using (var context = database.CreateContext())
        {
            Assert.Equal(1, await context.Categories.CountAsync());
            categoryId = (await context.Categories.SingleAsync()).Id;
            var start = Clock().GetLocalNow().DateTime.AddDays(5);
            context.Events.Add(new Event
            {
                Title = "In use", Description = "Fictional", Location = "Hall", StartDateTime = start,
                EndDateTime = start.AddHours(1), Capacity = 10, Status = EventStatus.Published,
                CreatedAt = start.AddDays(-6), CategoryId = categoryId, OrganizerId = organizerId
            });
            await context.SaveChangesAsync();
        }

        var delete = await PostAsync(admin, $"/AdminCategories/Delete/{categoryId}", $"/AdminCategories/DeleteConfirmed/{categoryId}");
        Assert.Equal(HttpStatusCode.Redirect, delete.StatusCode);
        await using var verify = database.CreateContext();
        Assert.True(await verify.Categories.AnyAsync(c => c.Id == categoryId));
    }

    [SqlServerFact]
    public async Task ParticipantRegistration_ConfirmThenDuplicate_OnSqlServer()
    {
        await using var database = await IsolatedSqlServerDatabase.CreateAsync();
        var clock = Clock();
        using var host = Host(database, clock);
        var organizerId = await AccountAsync(host, "organizer@example.test", RoleNames.Organizer);
        var participantId = await AccountAsync(host, "participant@example.test", null);

        int eventId;
        await using (var context = database.CreateContext())
        {
            var category = new Category { Name = "Social" };
            context.Categories.Add(category);
            await context.SaveChangesAsync();
            var start = clock.GetLocalNow().DateTime.AddDays(5);
            var eventItem = new Event
            {
                Title = "SQL Server registration", Description = "Fictional", Location = "Hall", StartDateTime = start,
                EndDateTime = start.AddHours(1), Capacity = 5, Status = EventStatus.Published,
                CreatedAt = start.AddDays(-6), CategoryId = category.Id, OrganizerId = organizerId
            };
            context.Events.Add(eventItem);
            await context.SaveChangesAsync();
            eventId = eventItem.Id;
        }

        var participant = Browser(host);
        await SignInAsync(participant, "participant@example.test");

        var first = await PostAsync(participant, $"/Events/Details/{eventId}", $"/Registrations/Register/{eventId}");
        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);
        var second = await PostAsync(participant, $"/Events/Details/{eventId}", $"/Registrations/Register/{eventId}");
        Assert.Equal(HttpStatusCode.Redirect, second.StatusCode);

        var details = await (await participant.GetAsync($"/Events/Details/{eventId}")).Content.ReadAsStringAsync();
        Assert.Contains("You are already registered for this Event.", details);

        await using var verify = database.CreateContext();
        Assert.Equal(1, await verify.Registrations.CountAsync(r => r.EventId == eventId && r.UserId == participantId));
    }
}
