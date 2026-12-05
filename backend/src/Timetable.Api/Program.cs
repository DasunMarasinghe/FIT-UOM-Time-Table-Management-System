
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentValidation;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.Validation;
using Timetable.Api.Data;
using Timetable.Api.Data.Interceptors;
using Timetable.Api.Data.Seed;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Services.Auth;
using Timetable.Api.Services.Academic;
using Timetable.Api.Services.Notifications;
using Timetable.Api.Services.Halls;
using Timetable.Application.Halls.Matching;
using Timetable.Application.Halls.Relocation;

using Timetable.Api.Services.Timetable;

var builder = WebApplication.CreateBuilder(args);

// Database connection
var connectionString = builder.Configuration
    .GetConnectionString("DefaultConnection");

if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "Database connection string is missing.");
}

builder.Services.AddSingleton<TimestampSoftDeleteInterceptor>();
builder.Services.AddDbContext<ApplicationDbContext>((services, options) =>
    options.UseNpgsql(connectionString)
        .AddInterceptors(services.GetRequiredService<TimestampSoftDeleteInterceptor>()));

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

// JWT configuration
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

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme =
            JwtBearerDefaults.AuthenticationScheme;

        options.DefaultChallengeScheme =
            JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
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
    });

// Application services
builder.Services.AddScoped<TokenService>();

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
builder.Services.AddScoped<AcademicSeeder>();

// Notifications module (Member 5). Other modules inject INotificationService.
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<INotificationService>(sp => sp.GetRequiredService<NotificationService>());

// Timetable module (Member 3): sessions, dated classes and clash checks
builder.Services.AddTimetableModule();
builder.Services.AddScoped<StudentTimetableSeeder>();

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
builder.Services.AddScoped<HallsSeeder>();

// GET /health: used by Docker and deployments to see that the API and database are up.
builder.Services.AddHealthChecks()
    .AddDbContextCheck<ApplicationDbContext>();

var app = builder.Build();

// HTTP pipeline
app.UseExceptionHandler();

// Outside Development (e.g. a Docker deployment), Database:MigrateOnStartup=true applies
// migrations at startup. Development always does, together with the seed data below.
if (!app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();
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
}

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health");

app.Run();

// Lets the integration tests (WebApplicationFactory<Program>) find this class.
public partial class Program;
