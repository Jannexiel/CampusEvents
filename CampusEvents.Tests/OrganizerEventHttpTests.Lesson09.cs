using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Reflection;
using CampusEvents.Controllers;
using CampusEvents.Models;
using CampusEvents.Security;
using CampusEvents.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace CampusEvents.Tests;

// Lesson 9: hardening, abuse prevention, diagnostics, time policy and cross-workflow coordination.
public partial class OrganizerEventHttpTests
{
    private const string TestIpHeader = "X-Test-Remote-IP";
    private const string HttpLoggingCategory = "Microsoft.AspNetCore.HttpLogging.HttpLoggingMiddleware";

    // ---------- test-only infrastructure ----------

    /// Test-only: lets a request choose its client address so limiter partitions are deterministic.
    private sealed class TestRemoteIpStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                if (context.Request.Headers.TryGetValue(TestIpHeader, out var value) &&
                    IPAddress.TryParse(value.ToString(), out var address))
                {
                    context.Connection.RemoteIpAddress = address;
                }
                await nextMiddleware();
            });
            next(app);
        };
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public ConcurrentQueue<(string Category, string Message)> Entries { get; } = new();
        public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, this);
        public void Dispose() { }

        private sealed class CapturingLogger(string category, CapturingLoggerProvider owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter) => owner.Entries.Enqueue((category, formatter(state, exception)));
        }
    }

    /// A fixed clock that can be switched to throw: a controlled unexpected fault without a production fault route.
    private sealed class FaultingClock : TimeProvider
    {
        private readonly FakeTimeProvider _inner = FixedClock();
        public bool Fault { get; set; }
        public override DateTimeOffset GetUtcNow() => Fault
            ? throw new InvalidOperationException("Temporary Lesson 9 fault SECRET-Server=prod;Password=Hunter2")
            : _inner.GetUtcNow();
        public override TimeZoneInfo LocalTimeZone => _inner.LocalTimeZone;
    }

    /// Signals when a host request reaches the point just before it opens its Event-lock transaction.
    private sealed class TransactionGate : DbTransactionInterceptor
    {
        private TaskCompletionSource<bool>? _armed;

        public Task Arm()
        {
            var source = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Volatile.Write(ref _armed, source);
            return source.Task;
        }

        public override ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(DbConnection connection,
            TransactionStartingEventData eventData, InterceptionResult<DbTransaction> result,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Exchange(ref _armed, null)?.TrySetResult(true);
            return base.TransactionStartingAsync(connection, eventData, result, cancellationToken);
        }
    }

    private static Action<IWebHostBuilder> Limits(int permitLimit, int windowSeconds) => builder =>
    {
        builder.UseSetting("AccountRateLimit:PermitLimit", permitLimit.ToString());
        builder.UseSetting("AccountRateLimit:WindowSeconds", windowSeconds.ToString());
        builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter, TestRemoteIpStartupFilter>());
    };

    private static Action<IWebHostBuilder> CaptureLogs(CapturingLoggerProvider provider) => builder =>
    {
        builder.UseSetting($"Logging:LogLevel:{HttpLoggingCategory}", "Information");
        builder.ConfigureLogging(logging => logging.AddProvider(provider));
    };

    private static Action<IWebHostBuilder> Combine(params Action<IWebHostBuilder>[] parts) =>
        builder => { foreach (var part in parts) part(builder); };

    private static HttpClient BrowserFrom(WebApplicationFactory<Program> host, string address)
    {
        var client = Browser(host);
        client.DefaultRequestHeaders.Add(TestIpHeader, address);
        return client;
    }

    private static Task<HttpResponseMessage> LoginPostAsync(HttpClient client, string token, string email, string password) =>
        SendFormAsync(client, "/Account/Login", new Dictionary<string, string>
        {
            ["Email"] = email, ["Password"] = password, ["ReturnUrl"] = "/Events",
            ["__RequestVerificationToken"] = token
        });

    private static Task<HttpResponseMessage> RegisterPostAsync(HttpClient client, string token, string email) =>
        SendFormAsync(client, "/Account/Register", new Dictionary<string, string>
        {
            ["DisplayName"] = "Fictional Student", ["Email"] = email, ["Password"] = Password,
            ["ConfirmPassword"] = Password, ["__RequestVerificationToken"] = token
        });

    // ---------- account-form request budget ----------

    [Fact]
    public async Task AccountPosts_RateLimit_AllowsThenRefuses429_ThenRecovers()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock(), Limits(permitLimit: 2, windowSeconds: 2));
        await AccountsAsync(host);

        using var client = BrowserFrom(host, "203.0.113.10");
        var loginToken = await FormTokenAsync(client, "/Account/Login");
        // Stage 1: allowed POSTs keep the normal Identity result (generic invalid-login form, no 429).
        for (var i = 0; i < 2; i++)
        {
            var allowed = await LoginPostAsync(client, loginToken, OwnerEmail, "WrongPassword1!");
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
            Assert.Contains("Invalid login attempt.", await allowed.Content.ReadAsStringAsync());
        }

        // Stage 2: budget exhausted for this path and partition.
        var refused = await LoginPostAsync(client, loginToken, OwnerEmail, "WrongPassword1!");
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal("Too many attempts. Please try again later.", await refused.Content.ReadAsStringAsync());
        Assert.True(refused.Headers.TryGetValues("Retry-After", out var retryAfter));
        Assert.True(int.Parse(retryAfter!.Single()) >= 1);

        // Stage 3: account creation has its own budget; the rejected create writes no user row.
        var registerToken = await FormTokenAsync(client, "/Account/Register");
        Assert.Equal(HttpStatusCode.Redirect, (await RegisterPostAsync(client, registerToken, "fictional1@example.test")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await RegisterPostAsync(client, registerToken, "fictional2@example.test")).StatusCode);
        var rejectedCreate = await RegisterPostAsync(client, registerToken, "rejected@example.test");
        Assert.Equal(HttpStatusCode.TooManyRequests, rejectedCreate.StatusCode);
        await using (var check = database.CreateContext())
            Assert.False(await check.Users.AnyAsync(user => user.Email == "rejected@example.test"));

        // A different client address is a separate partition.
        using var other = BrowserFrom(host, "203.0.113.20");
        var otherToken = await FormTokenAsync(other, "/Account/Login");
        Assert.Equal(HttpStatusCode.OK, (await LoginPostAsync(other, otherToken, OwnerEmail, "WrongPassword1!")).StatusCode);

        // Stage 4: after the short test window the original partition works normally again, including a real sign-in.
        await Task.Delay(TimeSpan.FromSeconds(2.5));
        var recovered = await LoginPostAsync(client, loginToken, OwnerEmail, Password);
        Assert.Equal(HttpStatusCode.Redirect, recovered.StatusCode);
        Assert.Equal("/Events", Location(recovered).AbsolutePath);
    }

    [Fact]
    public async Task AccountPolicy_AppliesToAccountFormsOnly_NotEventRegistration()
    {
        static string? Policy(Type controller, string action, Type parameter) =>
            controller.GetMethod(action, new[] { parameter })?.GetCustomAttribute<EnableRateLimitingAttribute>()?.PolicyName;

        Assert.Equal("account-post", Policy(typeof(AccountController), "Login", typeof(CampusEvents.ViewModels.LoginViewModel)));
        Assert.Equal("account-post", Policy(typeof(AccountController), "Register", typeof(CampusEvents.ViewModels.RegisterViewModel)));
        Assert.Null(Policy(typeof(RegistrationsController), "Register", typeof(int)));

        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock(), Limits(permitLimit: 1, windowSeconds: 60));
        var (ownerId, _) = await AccountsAsync(host);
        var categoryId = await CategoryAsync(database);
        using var participant = BrowserFrom(host, "203.0.113.30");
        await SignInAsync(participant, ParticipantEmail); // consumes the single Login permit
        var token = await FormTokenAsync(participant, "/Registrations/Mine");
        for (var i = 1; i <= 3; i++)
        {
            var eventId = await EventAsync(database, categoryId, ownerId, $"Unthrottled {i}", EventStatus.Published);
            var post = await SendFormAsync(participant, $"/Registrations/Register/{eventId}",
                new Dictionary<string, string> { ["__RequestVerificationToken"] = token });
            Assert.Equal($"/Events/Details/{eventId}", Location(post).AbsolutePath);
        }
        await using var check = database.CreateContext();
        Assert.Equal(3, await check.Registrations.CountAsync());
    }

    // ---------- production-safe error response ----------

    [Fact]
    public async Task UnexpectedFault_NonDevelopment_ReturnsGeneric500_ExpectedRefusalsKeepTheirResponses()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        var clock = new FaultingClock();
        using var host = CreateHost(database, FixedClock(), builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
        }));
        await AccountsAsync(host);
        using var visitor = Browser(host);

        var direct = await visitor.GetAsync("/Home/Error");
        Assert.Equal(HttpStatusCode.InternalServerError, direct.StatusCode);
        Assert.Contains("Something went wrong", await direct.Content.ReadAsStringAsync());

        clock.Fault = true;
        var fault = await visitor.GetAsync("/Events");
        Assert.Equal(HttpStatusCode.InternalServerError, fault.StatusCode);
        var html = await fault.Content.ReadAsStringAsync();
        Assert.Contains("<h1>Something went wrong</h1>", html);
        Assert.Contains("We could not complete your request. Please try again later.", html);
        Assert.Contains("href=\"/Events\"", html);
        Assert.Contains("<strong>Reference:</strong>", html);
        foreach (var leak in new[] { "Temporary Lesson 9 fault", "SECRET", "Password=", "InvalidOperationException", "   at ", "Server=", @"C:\" })
            Assert.DoesNotContain(leak, html);
        Assert.Contains("no-store", fault.Headers.CacheControl?.ToString() ?? string.Empty);
        clock.Fault = false;

        // Expected refusals are not converted into 500.
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync("/Events/Details/999999")).StatusCode);
        Assert.Equal("/Account/Login", Location(await visitor.GetAsync("/Registrations/Mine")).AbsolutePath);
        using var participant = Browser(host);
        await SignInAsync(participant, ParticipantEmail);
        Assert.Equal("/Account/AccessDenied", Location(await participant.GetAsync("/Admin")).AbsolutePath);
        var tokenless = await participant.PostAsync("/Account/Logout", new FormUrlEncodedContent(new Dictionary<string, string>()));
        Assert.Equal(HttpStatusCode.BadRequest, tokenless.StatusCode);
    }

    // ---------- metadata-only HTTP request logging ----------

    [Fact]
    public async Task HttpLogging_RecordsMetadataForGet429And500_WithoutSensitiveValues()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        var logs = new CapturingLoggerProvider();
        var clock = new FaultingClock();
        using var host = CreateHost(database, FixedClock(), Combine(Limits(1, 60), CaptureLogs(logs),
            builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
            })));
        await AccountsAsync(host);
        using var client = BrowserFrom(host, "198.51.100.7");

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Events?search=QUERY-SECRET-123")).StatusCode);
        var token = await FormTokenAsync(client, "/Account/Login");
        const string fictionalPassword = "FictionalPassword-SECRET-9";
        Assert.Equal(HttpStatusCode.OK, (await LoginPostAsync(client, token, "roster-person@example.test", fictionalPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await LoginPostAsync(client, token, "roster-person@example.test", fictionalPassword)).StatusCode);
        clock.Fault = true;
        Assert.Equal(HttpStatusCode.InternalServerError, (await client.GetAsync("/Events")).StatusCode);
        clock.Fault = false;

        var http = logs.Entries.Where(entry => entry.Category == HttpLoggingCategory).Select(entry => entry.Message).ToList();
        Assert.NotEmpty(http); // logging was enabled and captured something before any redaction claim
        Assert.Contains(http, m => m.Contains("Method: GET") && m.Contains("Path: /Events") && m.Contains("StatusCode: 200") && m.Contains("Duration:"));
        Assert.Contains(http, m => m.Contains("Method: POST") && m.Contains("Path: /Account/Login") && m.Contains("StatusCode: 429") && m.Contains("Duration:"));
        Assert.Contains(http, m => m.Contains("StatusCode: 500") && m.Contains("Duration:") &&
            (m.Contains("Path: /Events") || m.Contains("Path: /Home/Error")));
        foreach (var message in http)
        {
            foreach (var secret in new[] { fictionalPassword, token, "QUERY-SECRET-123", "roster-person@example.test",
                         ".AspNetCore", "Cookie", "RequestVerificationToken", "Password=", "Query" })
                Assert.DoesNotContain(secret, message);
        }
    }

    // ---------- bounded security events ----------

    [Fact]
    public async Task SecurityEvents_UseServerResolvedActor_AndNeverContainRosterOrSecrets()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        var logs = new CapturingLoggerProvider();
        var clock = new FaultingClock();
        using var host = CreateHost(database, FixedClock(), Combine(CaptureLogs(logs),
            builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
            })));
        var (ownerId, otherId) = await AccountsAsync(host);
        var categoryId = await CategoryAsync(database);
        var ownersEvent = await EventAsync(database, categoryId, ownerId, "Owner Roster", EventStatus.Published);
        var othersEvent = await EventAsync(database, categoryId, otherId, "Other Roster", EventStatus.Published);
        string participantId;
        await using (var arrange = database.CreateContext())
        {
            participantId = await arrange.Users.Where(u => u.Email == ParticipantEmail).Select(u => u.Id).SingleAsync();
            arrange.Registrations.AddRange(
                new Registration { UserId = participantId, EventId = ownersEvent, CreatedAt = FixedClock().GetLocalNow().DateTime },
                new Registration { UserId = participantId, EventId = othersEvent, CreatedAt = FixedClock().GetLocalNow().DateTime });
            await arrange.SaveChangesAsync();
        }

        // (a) ordinary Organizer requests a foreign roster: 404, nothing disclosed, safe denial event.
        using var ordinary = Browser(host);
        await SignInAsync(ordinary, OtherEmail);
        var denied = await ordinary.GetAsync($"/Events/Registrations/{ownersEvent}");
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        Assert.DoesNotContain(ParticipantEmail, await denied.Content.ReadAsStringAsync());

        // (b) dual-role Organizer+Administrator grants Organizer with a forged ActorId field, then repeats.
        await GrantAdministratorAsync(host, OwnerEmail);
        using var admin = Browser(host);
        await SignInAsync(admin, OwnerEmail);
        var token = await FormTokenAsync(admin, "/AdminUsers");
        var fields = new Dictionary<string, string> { ["__RequestVerificationToken"] = token, ["ActorId"] = "forged-actor" };
        Assert.Equal("/AdminUsers", Location(await SendFormAsync(admin, $"/AdminUsers/GrantOrganizer/{participantId}", fields)).AbsolutePath);
        Assert.Equal("/AdminUsers", Location(await SendFormAsync(admin, $"/AdminUsers/GrantOrganizer/{participantId}", fields)).AbsolutePath);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/Events/Registrations/{othersEvent}")).StatusCode);

        // (c) controlled unexpected fault (anonymous: the faulting clock would also break cookie validation).
        using var visitor = Browser(host);
        clock.Fault = true;
        var fault = await visitor.GetAsync("/Events");
        clock.Fault = false;
        Assert.Equal(HttpStatusCode.InternalServerError, fault.StatusCode);
        var faultHtml = await fault.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Temporary Lesson 9 fault", faultHtml);
        Assert.DoesNotContain(ParticipantEmail, faultHtml);

        var security = logs.Entries.Where(e => e.Message.StartsWith("Security action ")).Select(e => e.Message).ToList();
        Assert.Contains(security, m => m.Contains($"RegistrationRosterRead by {otherId} on Event/{ownersEvent}: DeniedNotFoundOrForeign"));
        Assert.Single(security, m => m.Contains($"OrganizerGrant by {ownerId} on User/{participantId}: Succeeded"));
        Assert.Contains(security, m => m.Contains($"OrganizerGrant by {ownerId} on User/{participantId}: RejectedAlreadyOrganizer"));
        Assert.Contains(security, m => m.Contains($"ForeignRegistrationRosterRead by {ownerId} on Event/{othersEvent}: Succeeded"));
        Assert.All(security, m => Assert.Matches(@"; trace \S+$", m));
        foreach (var message in logs.Entries.Where(e => e.Category.StartsWith("CampusEvents.")).Select(e => e.Message))
        {
            foreach (var secret in new[] { "forged-actor", ParticipantEmail, Password, ".AspNetCore", "Server=", "Password=" })
                Assert.DoesNotContain(secret, message);
        }
    }

    // ---------- application time policy ----------

    private static TimeZoneInfo Zone(string id, double hours) =>
        TimeZoneInfo.CreateCustomTimeZone(id, TimeSpan.FromHours(hours), id, id);

    [Fact]
    public void ApplicationClock_UsesConfiguredZone_NotHostZone()
    {
        var host = new FakeTimeProvider(new DateTimeOffset(2026, 4, 15, 16, 0, 0, TimeSpan.Zero));
        host.SetLocalTimeZone(Zone("HostUtcPlus9", 9));
        var clock = new ApplicationTimeProvider(host, Zone("AppUtcMinus4", -4));

        Assert.Equal(new DateTime(2026, 4, 16, 1, 0, 0), host.GetLocalNow().DateTime);   // host interpretation
        Assert.Equal(new DateTime(2026, 4, 15, 12, 0, 0), clock.GetLocalNow().DateTime);  // application interpretation
        Assert.Equal(host.GetUtcNow(), clock.GetUtcNow());
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public async Task ApplicationClock_PublishBoundary_OnHostWithDifferentZone(int offsetSeconds, bool shouldPublish)
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        var hostClock = new FakeTimeProvider(new DateTimeOffset(2026, 4, 15, 16, 0, 0, TimeSpan.Zero));
        hostClock.SetLocalTimeZone(Zone("HostUtcPlus9", 9));
        var appClock = new ApplicationTimeProvider(hostClock, Zone("AppUtcMinus4", -4));
        using var host = CreateHost(database, appClock);
        var (ownerId, _) = await AccountsAsync(host);
        var categoryId = await CategoryAsync(database);
        var id = await EventAsync(database, categoryId, ownerId, "Zone Boundary Draft", EventStatus.Draft);
        await SetStartAsync(database, id, new DateTime(2026, 4, 15, 12, 0, 0).AddSeconds(offsetSeconds));

        using var browser = Browser(host);
        await SignInAsync(browser, OwnerEmail);
        Assert.Equal("/Events/Manage", Location(await CommandAsync(browser, $"/Events/Publish/{id}")).AbsolutePath);
        Assert.Equal(shouldPublish ? EventStatus.Published : EventStatus.Draft, (await ReadEventAsync(database, id)).Status);
    }

    [Fact]
    public void ApplicationClock_DstZone_FollowsTheZoneRules_GapAndOverlapArePolicyDecisions()
    {
        // Fictional zone: UTC-05, daylight time (UTC-04) from the 2nd Sunday of March to the 1st Sunday of November.
        var rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(DateTime.MinValue.Date, DateTime.MaxValue.Date,
            TimeSpan.FromHours(1),
            TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 2, DayOfWeek.Sunday),
            TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 11, 1, DayOfWeek.Sunday));
        var dstZone = TimeZoneInfo.CreateCustomTimeZone("CemsDstTest", TimeSpan.FromHours(-5), "CEMS DST test",
            "CEMS standard", "CEMS daylight", new[] { rule });

        var winter = new ApplicationTimeProvider(new FakeTimeProvider(new DateTimeOffset(2026, 1, 15, 17, 0, 0, TimeSpan.Zero)), dstZone);
        var summer = new ApplicationTimeProvider(new FakeTimeProvider(new DateTimeOffset(2026, 7, 15, 17, 0, 0, TimeSpan.Zero)), dstZone);
        Assert.Equal(new DateTime(2026, 1, 15, 12, 0, 0), winter.GetLocalNow().DateTime);
        Assert.Equal(new DateTime(2026, 7, 15, 13, 0, 0), summer.GetLocalNow().DateTime);

        // Stored Event times are zone-less wall-clock values: 02:30 on 2026-03-08 never occurs and 01:30 on
        // 2026-11-01 occurs twice. How CEMS treats them is recorded as BLOCKED—POLICY UNDECIDED.
        Assert.True(dstZone.IsInvalidTime(new DateTime(2026, 3, 8, 2, 30, 0)));
        Assert.True(dstZone.IsAmbiguousTime(new DateTime(2026, 11, 1, 1, 30, 0)));
    }

    private static IEnumerable<Exception> Flatten(Exception? error)
    {
        Assert.NotNull(error);
        for (var current = error; current is not null; current = current.InnerException)
        {
            yield return current;
            if (current is AggregateException aggregate)
                foreach (var inner in aggregate.InnerExceptions.SelectMany(Flatten)) yield return inner;
        }
    }

    [Fact]
    public void Startup_InvalidTimeZoneId_FailsFast()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:DefaultConnection", "Data Source=:memory:");
            builder.UseSetting("Application:TimeZoneId", "Not/A_Real_Zone");
        });
        var error = Record.Exception(() => factory.CreateClient());
        Assert.Contains(Flatten(error), e => e is TimeZoneNotFoundException);
    }

    [Fact]
    public void Startup_ProductionWithoutTimeZone_FailsFast()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ConnectionStrings:DefaultConnection", "Data Source=:memory:");
        });
        var error = Record.Exception(() => factory.CreateClient());
        Assert.Contains(Flatten(error), e => e is InvalidOperationException && e.Message.Contains("Application:TimeZoneId"));
    }

    // ---------- controlled cross-workflow interleavings ----------

    [Theory]
    [InlineData("edit-then-publish")]
    [InlineData("publish-then-edit")]
    [InlineData("edit-then-cancel")]
    [InlineData("cancel-then-edit")]
    [InlineData("edit-then-admincancel")]
    [InlineData("admincancel-then-edit")]
    [InlineData("edit-then-registrationcancel")]
    [InlineData("registrationcancel-then-edit")]
    [InlineData("register-then-cancel")]
    [InlineData("cancel-then-register")]
    public async Task CrossWorkflow_LockOrder_SecondWriterSeesFirstCommittedState(string schedule)
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        var clock = FixedClock();
        var now = clock.GetLocalNow().DateTime;
        var gate = new TransactionGate();
        using var host = CreateHost(database, clock, builder => builder.ConfigureTestServices(services =>
            services.ConfigureDbContext<CampusEvents.Data.ApplicationDbContext>(options => options.AddInterceptors(gate))));
        var (ownerId, otherId) = await AccountsAsync(host);
        var categoryId = await CategoryAsync(database);
        var status = schedule is "edit-then-publish" or "publish-then-edit" ? EventStatus.Draft : EventStatus.Published;
        var eventId = await EventAsync(database, categoryId, ownerId, "Interleaving Event", status);
        string participantId;
        int participantRegistration = 0;
        await using (var arrange = database.CreateContext())
        {
            participantId = await arrange.Users.Where(u => u.Email == ParticipantEmail).Select(u => u.Id).SingleAsync();
            if (schedule is "edit-then-registrationcancel" or "registrationcancel-then-edit")
            {
                var own = new Registration { UserId = participantId, EventId = eventId, CreatedAt = now };
                arrange.Registrations.Add(own);
                if (schedule == "registrationcancel-then-edit")
                    arrange.Registrations.Add(new Registration { UserId = otherId, EventId = eventId, CreatedAt = now });
                await arrange.SaveChangesAsync();
                participantRegistration = own.Id;
            }
        }
        if (schedule == "edit-then-admincancel") await GrantAdministratorAsync(host, OtherEmail);

        // Waiting writer: the real Lesson 9 command, authenticated and holding a valid token before the lock.
        var actorEmail = schedule switch
        {
            "edit-then-admincancel" => OtherEmail,
            "edit-then-registrationcancel" or "cancel-then-register" => ParticipantEmail,
            _ => OwnerEmail
        };
        using var actor = Browser(host);
        await SignInAsync(actor, actorEmail);
        var token = await FormTokenAsync(actor, actorEmail == ParticipantEmail ? "/Registrations/Mine" : "/Events/Create");
        var form = new Dictionary<string, string> { ["__RequestVerificationToken"] = token };
        var edit = ValidFields(categoryId, token);
        if (schedule == "registrationcancel-then-edit") edit["Capacity"] = "1";
        Func<Task<HttpResponseMessage>> waitingCommand = schedule switch
        {
            "edit-then-publish" => () => SendFormAsync(actor, $"/Events/Publish/{eventId}", form),
            "edit-then-cancel" or "register-then-cancel" => () => SendFormAsync(actor, $"/Events/Cancel/{eventId}", form),
            "edit-then-admincancel" => () => SendFormAsync(actor, $"/Admin/CancelEvent/{eventId}?page=2&pageSize=25", form),
            "edit-then-registrationcancel" => () => SendFormAsync(actor, $"/Registrations/Cancel/{participantRegistration}", form),
            "cancel-then-register" => () => SendFormAsync(actor, $"/Registrations/Register/{eventId}", form),
            _ => () => SendFormAsync(actor, $"/Events/Edit/{eventId}", edit) // *-then-edit
        };

        // First writer: holds the database write lock (BEGIN IMMEDIATE) and applies its committed effect.
        await using var holder = database.CreateContext();
        var transaction = await holder.Database.BeginTransactionAsync();
        var committed = false;
        try
        {
            var held = await holder.Events.SingleAsync(e => e.Id == eventId);
            switch (schedule)
            {
                case "edit-then-publish" or "edit-then-cancel" or "edit-then-admincancel" or "edit-then-registrationcancel":
                    held.StartDateTime = now.AddHours(-1); held.EndDateTime = now.AddHours(1); break;
                case "publish-then-edit": held.Status = EventStatus.Published; break;
                case "cancel-then-edit" or "admincancel-then-edit" or "cancel-then-register": held.Status = EventStatus.Cancelled; break;
                case "registrationcancel-then-edit":
                    holder.Registrations.Remove(await holder.Registrations.SingleAsync(r => r.Id == participantRegistration)); break;
                case "register-then-cancel":
                    holder.Registrations.Add(new Registration { UserId = otherId, EventId = eventId, CreatedAt = now }); break;
            }
            await holder.SaveChangesAsync();

            var reachedGate = gate.Arm();
            var pending = Task.Run(waitingCommand);
            await reachedGate.WaitAsync(TimeSpan.FromSeconds(15)); // B is about to open its Event-lock transaction
            await Task.Delay(300);
            Assert.False(pending.IsCompleted, "The second writer must still be blocked on the Event lock.");

            await transaction.CommitAsync();
            committed = true;
            var response = await pending.WaitAsync(TimeSpan.FromSeconds(40));

            await using var verify = database.CreateContext();
            var saved = await verify.Events.AsNoTracking().SingleAsync(e => e.Id == eventId);
            var registrations = await verify.Registrations.CountAsync(r => r.EventId == eventId);
            Assert.Equal(ownerId, saved.OrganizerId);
            switch (schedule)
            {
                case "edit-then-publish":
                    Assert.Equal("/Events/Manage", Location(response).AbsolutePath);
                    Assert.Equal(EventStatus.Draft, saved.Status); break;
                case "publish-then-edit":
                    Assert.Equal("/Events/Manage", Location(response).AbsolutePath);
                    Assert.Equal(EventStatus.Published, saved.Status);
                    Assert.Equal("Robotics Workshop", saved.Title); break;
                case "edit-then-cancel":
                    Assert.Equal("/Events/Manage", Location(response).AbsolutePath);
                    Assert.Equal(EventStatus.Published, saved.Status); break;
                case "cancel-then-edit" or "admincancel-then-edit":
                    Assert.Equal("/Events/Manage", Location(response).AbsolutePath);
                    Assert.Equal(EventStatus.Cancelled, saved.Status);
                    Assert.Equal("Interleaving Event", saved.Title); break;
                case "edit-then-admincancel":
                    Assert.Equal("/Admin/Events?page=2&pageSize=25", Location(response).PathAndQuery);
                    Assert.Equal(EventStatus.Published, saved.Status); break;
                case "edit-then-registrationcancel":
                    Assert.Equal("/Registrations/Mine", Location(response).AbsolutePath);
                    Assert.True(await verify.Registrations.AnyAsync(r => r.Id == participantRegistration)); break;
                case "registrationcancel-then-edit":
                    Assert.Equal("/Events/Manage", Location(response).AbsolutePath);
                    Assert.Equal(1, saved.Capacity);
                    Assert.Equal(1, registrations); break;
                case "register-then-cancel":
                    Assert.Equal("/Events/Manage", Location(response).AbsolutePath);
                    Assert.Equal(EventStatus.Cancelled, saved.Status);
                    Assert.Equal(1, registrations);
                    Assert.True(registrations <= saved.Capacity); break;
                case "cancel-then-register":
                    Assert.Equal("/Events", Location(response).AbsolutePath);
                    Assert.Equal(0, registrations); break;
            }
        }
        finally
        {
            if (!committed) await transaction.RollbackAsync();
            await transaction.DisposeAsync();
        }
    }

    // ---------- Exercise: authorization regression (focused HTTP regression) ----------

    [Fact]
    public async Task AuthorizationRegression_RosterRequiresOrganizerAndOwnership_AndMutationsStayGuarded()
    {
        await using var database = await IsolatedSqliteDatabase.CreateAsync();
        using var host = CreateHost(database, FixedClock());
        var (ownerId, _) = await AccountsAsync(host);
        var categoryId = await CategoryAsync(database);
        var eventId = await EventAsync(database, categoryId, ownerId, "Guarded Roster", EventStatus.Published);
        await using (var arrange = database.CreateContext())
        {
            var participantId = await arrange.Users.Where(u => u.Email == ParticipantEmail).Select(u => u.Id).SingleAsync();
            arrange.Registrations.Add(new Registration { UserId = participantId, EventId = eventId,
                CreatedAt = FixedClock().GetLocalNow().DateTime });
            await arrange.SaveChangesAsync();
        }
        var before = EventFields(await ReadEventAsync(database, eventId));

        using var participant = Browser(host);
        await SignInAsync(participant, ParticipantEmail);
        var roster = await participant.GetAsync($"/Events/Registrations/{eventId}");
        Assert.Equal(HttpStatusCode.Redirect, roster.StatusCode);
        Assert.Equal("/Account/AccessDenied", Location(roster).AbsolutePath);
        var cancel = await SendFormAsync(participant, $"/Events/Cancel/{eventId}",
            new Dictionary<string, string> { ["__RequestVerificationToken"] = await FormTokenAsync(participant, "/Registrations/Mine") });
        Assert.Equal("/Account/AccessDenied", Location(cancel).AbsolutePath);

        using var foreign = Browser(host);
        await SignInAsync(foreign, OtherEmail);
        var foreignRoster = await foreign.GetAsync($"/Events/Registrations/{eventId}");
        Assert.Equal(HttpStatusCode.NotFound, foreignRoster.StatusCode);
        Assert.DoesNotContain(ParticipantEmail, await foreignRoster.Content.ReadAsStringAsync());

        using var owner = Browser(host);
        await SignInAsync(owner, OwnerEmail);
        var allowed = await owner.GetAsync($"/Events/Registrations/{eventId}");
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.Contains(ParticipantEmail, await allowed.Content.ReadAsStringAsync());
        Assert.Equal(before, EventFields(await ReadEventAsync(database, eventId)));
    }
}
