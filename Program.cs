using System.Threading.RateLimiting;
using CampusEvents.Data;
using CampusEvents.Models;
using CampusEvents.Services;
using Microsoft.AspNetCore.HttpLogging;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' was not found.");

// Development and the automated tests use SQLite; the deployed application uses Azure SQL
// (Database__Provider=SqlServer). Schema changes are never applied by the web process.
var databaseProvider = DatabaseProvider.Resolve(builder.Configuration);

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    DatabaseProvider.Configure(options, databaseProvider, connectionString));

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.User.RequireUniqueEmail = true;

    options.Password.RequiredLength = 8;
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireNonAlphanumeric = false;

    options.SignIn.RequireConfirmedAccount = false;
})
.AddEntityFrameworkStores<ApplicationDbContext>();

// Application clock: one explicitly configured application time zone (Application:TimeZoneId) is used for
// every wall-clock eligibility decision, independent of the server's own zone. Production must configure it;
// Development/Testing fall back to the machine zone (tests replace the clock with a fixed one).
var applicationTimeZoneId = builder.Configuration["Application:TimeZoneId"];
TimeZoneInfo applicationTimeZone;
if (string.IsNullOrWhiteSpace(applicationTimeZoneId))
{
    if (builder.Environment.IsProduction())
    {
        throw new InvalidOperationException(
            "Application:TimeZoneId must be configured in Production (approved application time-zone policy).");
    }

    applicationTimeZone = TimeZoneInfo.Local;
}
else
{
    // Throws TimeZoneNotFoundException / InvalidTimeZoneException at startup for an invalid identifier.
    applicationTimeZone = TimeZoneInfo.FindSystemTimeZoneById(applicationTimeZoneId);
}

builder.Services.AddSingleton<TimeProvider>(new ApplicationTimeProvider(TimeProvider.System, applicationTimeZone));

builder.Services.AddScoped<RegistrationService>();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
});

// Bounded abuse prevention for the two public account-form POSTs. Lab values (5 per minute per path and
// client address); the operator approves production budgets. Configurable so tests can use a short window.
var accountPermitLimit = builder.Configuration.GetValue("AccountRateLimit:PermitLimit", 5);
var accountWindow = TimeSpan.FromSeconds(builder.Configuration.GetValue("AccountRateLimit:WindowSeconds", 60));

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy("account-post", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: $"{context.Request.Path.Value?.ToLowerInvariant()}:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = accountPermitLimit,
                Window = accountWindow,
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            context.HttpContext.Response.Headers["Retry-After"] =
                Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
        }
        await context.HttpContext.Response.WriteAsync(
            "Too many attempts. Please try again later.", cancellationToken);
    };
});

// Metadata-only HTTP request logging: method, path, final status and duration. No query strings, headers,
// cookies or bodies. The category must be enabled at Information to emit entries.
builder.Services.AddHttpLogging(options =>
{
    options.LoggingFields =
        HttpLoggingFields.RequestMethod |
        HttpLoggingFields.RequestPath |
        HttpLoggingFields.ResponseStatusCode |
        HttpLoggingFields.Duration;
    options.CombineLogs = true;
});

var app = builder.Build();

// One-time, operator-run production Administrator bootstrap (never an HTTP endpoint):
//   dotnet CampusEvents.dll bootstrap-admin
// with Bootstrap__AdminEmail and Bootstrap__AdminPassword supplied only in the operator's own environment.
if (args.Contains(ProductionBootstrap.CommandName, StringComparer.OrdinalIgnoreCase))
{
    using var bootstrapScope = app.Services.CreateScope();
    Environment.ExitCode = await ProductionBootstrap.RunAsync(bootstrapScope.ServiceProvider, app.Configuration);
    return;
}

app.UseHttpLogging();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var services = scope.ServiceProvider;
    var db = services.GetRequiredService<ApplicationDbContext>();

    await DbInitializer.SeedAsync(db);
    await IdentitySeedData.SeedAsync(services, builder.Configuration);
}

app.Run();

// Exposes the entry point to WebApplicationFactory<Program> in CampusEvents.Tests.
public partial class Program { }
