
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.RateLimiting;
using Timetable.Api.Common.Validation;
using Timetable.Api.Data;
using Timetable.Api.Data.Interceptors;
using Timetable.Api.Data.Seed;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Services.Academic;
using Timetable.Api.Services.Audit;
using Timetable.Api.Services.Auth;
using Timetable.Api.Services.Halls;
using Timetable.Api.Services.Notifications;
using Timetable.Api.Services.Notifications.Email;
using Timetable.Api.Services.Timetable;
using Timetable.Api.Services.Users;
using Timetable.Application.Halls.Matching;
using Timetable.Application.Halls.Relocation;

var builder = WebApplication.CreateBuilder(args);

// Database connection
var connectionString = builder.Configuration
    .GetConnectionString("DefaultConnection");

if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "Database connection string is missing.");
}

builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<AuditInterceptor>();
builder.Services.AddSingleton<TimestampSoftDeleteInterceptor>();
builder.Services.AddDbContext<ApplicationDbContext>((services, options) =>
    options.UseNpgsql(connectionString)
        // The audit log first: the other one turns deletes into updates.
        .AddInterceptors(
            services.GetRequiredService<AuditInterceptor>(),
            services.GetRequiredService<TimestampSoftDeleteInterceptor>()));

// ASP.NET Core Identity
builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireNonAlphanumeric = false;
        options.User.RequireUniqueEmail = true;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

// Sign-in. Keycloak:Enabled = true: Keycloak signs people in and keeps the passwords; the API only
// accepts Keycloak's tokens. Otherwise the API signs people in itself and makes its own JWTs.
builder.Services.Configure<KeycloakOptions>(builder.Configuration.GetSection(KeycloakOptions.Section));
var keycloak = builder.Configuration.GetSection(KeycloakOptions.Section).Get<KeycloakOptions>() ?? new KeycloakOptions();

var authentication = builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
});

if (keycloak.Enabled)
{
    if (string.IsNullOrWhiteSpace(keycloak.Url))
    {
        throw new InvalidOperationException("Keycloak:Url is missing.");
    }

    authentication.AddJwtBearer(options =>
    {
        var tunnel = keycloak.DevTunnelOrigin;
        if (!string.IsNullOrEmpty(tunnel) &&
            (!builder.Environment.IsDevelopment() ||
             !Uri.TryCreate(tunnel, UriKind.Absolute, out var uri) ||
             uri.Scheme != "https" || !uri.Host.EndsWith(".devtunnels.ms", StringComparison.Ordinal) ||
             tunnel != $"https://{uri.Host}"))
        {
            throw new InvalidOperationException("Use an exact HTTPS dev tunnel origin only in Development.");
        }
        options.Authority = keycloak.Authority;
        options.MetadataAddress = $"{keycloak.BackchannelUrl}/realms/{keycloak.Realm}/.well-known/openid-configuration";
        options.RequireHttpsMetadata = keycloak.RequireHttpsMetadata;
        // Read Keycloak's claim names as they are ("sub", "email").
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = keycloak.Authority,
            ValidIssuers = string.IsNullOrEmpty(tunnel) ? null : [$"{tunnel}/realms/{keycloak.Realm}"],
            ValidateAudience = true,
            ValidAudience = keycloak.ApiClientId,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ClockSkew = TimeSpan.FromMinutes(1),
        };
        options.Events = new JwtBearerEvents
        {
            // The token is genuine; now find the timetable account and its roles.
            OnTokenValidated = async context =>
            {
                var linker = context.HttpContext.RequestServices.GetRequiredService<KeycloakUserLinker>();
                var user = await linker.ToTimetableUserAsync(context.Principal!, context.HttpContext.RequestAborted);
                if (user is null)
                {
                    context.Fail("This Keycloak account has no active timetable account.");
                    return;
                }

                context.Principal = user;
            },
        };
    });

    builder.Services.AddScoped<KeycloakUserLinker>();
}
else
{
    var jwtKey = builder.Configuration["Jwt:Key"];

    if (string.IsNullOrWhiteSpace(jwtKey))
    {
        throw new InvalidOperationException(
            "JWT signing key is missing.");
    }

    var jwtIssuer = builder.Configuration["Jwt:Issuer"];
    var jwtAudience = builder.Configuration["Jwt:Audience"];

    if (string.IsNullOrWhiteSpace(jwtIssuer) ||
        string.IsNullOrWhiteSpace(jwtAudience))
    {
        throw new InvalidOperationException(
            "JWT issuer or audience is missing.");
    }

    var signingKey = new SymmetricSecurityKey(
        Convert.FromBase64String(jwtKey));

    authentication.AddJwtBearer(options =>
    {
        options.TokenValidationParameters =
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwtIssuer,
                ValidateAudience = true,
                ValidAudience = jwtAudience,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = signingKey,
                ClockSkew = TimeSpan.FromMinutes(1)
            };
        options.Events = new JwtBearerEvents
        {
            // Use the account's roles as they are now, and refuse deleted or deactivated accounts.
            OnTokenValidated = async context =>
            {
                var principals = context.HttpContext.RequestServices.GetRequiredService<TimetablePrincipal>();
                var user = await principals.FromLocalTokenAsync(context.Principal!);
                if (user is null)
                {
                    context.Fail("This account does not exist or is deactivated.");
                    return;
                }

                context.Principal = user;
            },
        };
    });
}

// Creates accounts in Keycloak (Users page, seed data). One instance keeps the service-account token.
builder.Services.AddHttpClient(nameof(KeycloakAdminClient));
builder.Services.AddSingleton<IKeycloakAdminClient>(sp => new KeycloakAdminClient(
    sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(KeycloakAdminClient)),
    sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<KeycloakOptions>>(),
    sp.GetRequiredService<TimeProvider>(),
    sp.GetRequiredService<ILogger<KeycloakAdminClient>>()));

// Application services
builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<TimetablePrincipal>();
builder.Services.AddScoped<UserAccountService>();
builder.Services.AddScoped<AuditLogService>();
builder.Services.AddScoped<PasswordResetService>();

// Behind nginx (Docker) every request seems to come from the proxy. Read the real client
// address from X-Forwarded-For, but only when the request comes from a private network
// (the proxy), so a client on the internet cannot fake its address.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("10.0.0.0/8"));
    options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("172.16.0.0/12"));
    options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("192.168.0.0/16"));
});

// Sign-in attempts per client address per minute. Account lockout stops guessing one
// account's password; this stops trying one password on many accounts.
var loginsPerMinute = builder.Configuration.GetValue("RateLimiting:LoginsPerMinute", 10);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(RateLimitPolicies.Login, http =>
        RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = loginsPerMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            }));
    options.OnRejected = async (context, ct) =>
    {
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = "Too many attempts",
            Detail = "Too many sign-in attempts. Wait a minute and try again.",
            Instance = context.HttpContext.Request.Path,
        };
        problem.Extensions["code"] = "RATE_LIMITED";
        await context.HttpContext.Response.WriteAsJsonAsync(
            problem, options: null, contentType: "application/problem+json", ct);
    };
});

// Controllers and OpenAPI
builder.Services
    .AddControllers(options => options.Filters.Add<FluentValidationFilter>())
    .AddJsonOptions(options =>
        // Enums in JSON as UPPER_SNAKE, matching the database: "DRAFT", "EXAM_WEEK"
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper)));
builder.Services.AddOpenApi();

// Errors as ProblemDetails with a "code" (VALIDATION, NOT_FOUND, DUPLICATE, IN_USE, ...)
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

// Academic data module (Member 2)
builder.Services.AddValidatorsFromAssemblyContaining<Program>();
builder.Services.AddScoped<DepartmentService>();
builder.Services.AddScoped<DegreeProgrammeService>();
builder.Services.AddScoped<BatchService>();
builder.Services.AddScoped<SubjectService>();
builder.Services.AddScoped<SemesterService>();
builder.Services.AddScoped<CalendarEventService>();
builder.Services.AddScoped<LecturerService>();
builder.Services.AddScoped<OfferingService>();
builder.Services.AddScoped<RolloverService>();
builder.Services.AddScoped<ImportService>();
builder.Services.AddScoped<AcademicSeeder>();

// Notifications module (Member 5). Other modules inject INotificationService.
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<INotificationService>(sp => sp.GetRequiredService<NotificationService>());

// Class requests and their approval workflow (Member 5)
builder.Services.AddScoped<Timetable.Api.Services.Requests.ClassRequestService>();

// Cancel, reschedule and relocate single classes (Member 5)
builder.Services.AddScoped<Timetable.Api.Services.Changes.ClassChangeService>();
builder.Services.AddScoped<Timetable.Api.Services.Changes.MaintenanceRelocationService>();

// Personal timetable and the lecturer and student dashboards (Member 5)
builder.Services.AddScoped<Timetable.Api.Services.Me.MyTimetableService>();
builder.Services.AddScoped<Timetable.Api.Services.Me.RoleDashboardService>();

// CA exam planner (Member 2)
builder.Services.AddScoped<Timetable.Application.Exams.ExamTimeFinder>();
builder.Services.AddScoped<Timetable.Api.Services.Exams.ExamService>();

// Reports and calendar subscriptions (Member 5). QuestPDF is free for publicly funded
// universities and for learning under its Community licence.
QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
builder.Services.AddScoped<Timetable.Api.Services.Reports.ReportService>();
builder.Services.AddScoped<Timetable.Api.Services.Calendar.CalendarFeedService>();

// Email copies of notices, sent in the background. No Email:Host = written to the log only.
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection(EmailOptions.Section));
var emailOptions = builder.Configuration.GetSection(EmailOptions.Section).Get<EmailOptions>() ?? new EmailOptions();
if (string.IsNullOrWhiteSpace(emailOptions.Host))
{
    builder.Services.AddSingleton<IEmailSender, LoggingEmailSender>();
}
else
{
    builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
}

builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddScoped<NotificationEmailDispatcher>();

// "Class starts soon" notices, sent in the background (Member 5)
builder.Services.Configure<ReminderOptions>(builder.Configuration.GetSection(ReminderOptions.Section));
builder.Services.AddScoped<ClassReminderService>();
if (builder.Configuration.GetValue("Reminders:WorkerEnabled", true))
{
    builder.Services.AddHostedService<ClassReminderWorker>();
}
if (emailOptions.WorkerEnabled)
{
    builder.Services.AddHostedService<NotificationEmailWorker>();
}

// Timetable module (Member 3): sessions, dated classes and clash checks
builder.Services.AddTimetableModule();
builder.Services.AddScoped<StudentTimetableSeeder>();
builder.Services.AddScoped<SampleStudentsSeeder>();

// Halls and allocation module (Member 4)
builder.Services.AddScoped<BuildingService>();
builder.Services.AddScoped<HallService>();
builder.Services.AddScoped<EquipmentService>();
builder.Services.AddScoped<HallDetailsService>();
builder.Services.AddScoped<MaintenanceService>();
builder.Services.AddScoped<AllocationService>();
builder.Services.AddScoped<LecturerAvailabilityService>();
builder.Services.AddScoped<LecturerSuggestionService>();
builder.Services.AddScoped<WorkloadService>();
builder.Services.AddScoped<IHallCatalog, EfHallCatalog>();
builder.Services.AddScoped<IHallMatcher, HallMatcher>();
builder.Services.AddScoped<HallSuggestionService>();
builder.Services.AddScoped<RelocationPlanner>();
builder.Services.AddScoped<MaintenanceImpactService>();
builder.Services.AddScoped<HallAccess>();
builder.Services.AddScoped<HallsSeeder>();

// GET /health: used by Docker and deployments to see that the API and database are up.
builder.Services.AddHealthChecks()
    .AddDbContextCheck<ApplicationDbContext>();

var app = builder.Build();

// HTTP pipeline
app.UseForwardedHeaders();
app.UseExceptionHandler();

// Outside Development (e.g. a Docker deployment), Database:MigrateOnStartup=true applies
// migrations at startup, then creates the roles and the first administrator (FirstAdmin:*).
// Development always migrates, together with the seed data below.
if (!app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();
    await DbSeeder.SeedFirstAdminAsync(app.Services);
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    // Development only: apply migrations, then academic data, then roles + test users
    // (the test student is placed in a seeded batch), then that batch's sample timetable.
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<AcademicSeeder>().SeedAsync();
    await DbSeeder.SeedAsync(app.Services);
    await scope.ServiceProvider.GetRequiredService<HallsSeeder>().SeedAsync();
    await scope.ServiceProvider.GetRequiredService<StudentTimetableSeeder>().SeedAsync();
    // Sample students with index numbers, for the CA exam planner (after the test student exists).
    await scope.ServiceProvider.GetRequiredService<SampleStudentsSeeder>().SeedAsync();
}

// Queue native authenticator enrollment before the next interactive sign-in.
if (keycloak.Enabled && (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Database:MigrateOnStartup")))
{
    using var scope = app.Services.CreateScope();
    var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    var admin = scope.ServiceProvider.GetRequiredService<IKeycloakAdminClient>();
    foreach (var user in await users.GetUsersInRoleAsync(Roles.Admin))
    {
        if (user.KeycloakId is not { } id) continue;
        try
        {
            await admin.EnsureAdminOtpAsync(id, CancellationToken.None);
        }
        catch (KeycloakUserException ex)
        {
            app.Logger.LogWarning(ex, "Admin enrollment will be retried on sign-in.");
        }
    }
}

app.UseHttpsRedirection();

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health");

app.Run();

// Lets the integration tests (WebApplicationFactory<Program>) find this class.
public partial class Program;
