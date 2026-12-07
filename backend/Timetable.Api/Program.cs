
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
using Timetable.Api.Models;
using Timetable.Api.Services;
using Timetable.Api.Services.Academic;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Timetable.Api.Services.Notifications;
using Timetable.Api.Services.Notifications.Email;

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
if (emailOptions.WorkerEnabled)
{
    builder.Services.AddHostedService<NotificationEmailWorker>();
}

// Timetable module (Member 3): sessions, dated classes and clash checks
builder.Services.AddTimetableModule();

var app = builder.Build();

// HTTP pipeline
app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    // Development only: apply migrations, then seed roles + test admin user, then academic data.
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();
    await DbSeeder.SeedAsync(app.Services);
    await scope.ServiceProvider.GetRequiredService<AcademicSeeder>().SeedAsync();
}

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();

// Lets the integration tests (WebApplicationFactory<Program>) find this class.
public partial class Program;
