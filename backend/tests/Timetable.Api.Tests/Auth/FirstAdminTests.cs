using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;
using Timetable.Api.Contracts.Auth;
using Timetable.Api.Tests.Infrastructure;

namespace Timetable.Api.Tests.Auth;

/// <summary>A new Production system (empty database) must have a way to sign in.</summary>
public sealed class FirstAdminTests : IAsyncLifetime
{
    private const string Email = "first.admin@test.local";
    private const string Password = "FirstAdmin123";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17").Build();

    public Task InitializeAsync() => _postgres.StartAsync();

    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    [Fact]
    public async Task Production_creates_one_admin_who_can_add_users()
    {
        // Without the settings the system starts, but nobody can sign in.
        await using (var api = new ProductionApi(_postgres.GetConnectionString(), "", ""))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(api, Email, Password)).StatusCode);
        }

        await using (var api = new ProductionApi(_postgres.GetConnectionString(), Email, Password))
        {
            var login = await LoginAsync(api, Email, Password);
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);

            var auth = await login.Content.ReadFromJsonAsync<AuthResponse>();
            var client = api.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);
            var created = await client.PostAsJsonAsync("/api/v1/users", new
            {
                email = "coordinator@uom.lk", fullName = "New Coordinator",
                password = "Coordinator123", roles = new[] { "Coordinator" },
            });
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }

        // Later settings neither add a second administrator nor reset the first one's password.
        await using (var api = new ProductionApi(_postgres.GetConnectionString(), "other@test.local", "OtherAdmin123"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(api, "other@test.local", "OtherAdmin123")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await LoginAsync(api, Email, Password)).StatusCode);
        }
    }

    private static Task<HttpResponseMessage> LoginAsync(ProductionApi api, string email, string password) =>
        api.CreateClient().PostAsJsonAsync("/api/auth/login", new { email, password });

    private sealed class ProductionApi(string connection, string email, string password)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ConnectionStrings:DefaultConnection", connection);
            builder.UseSetting("Database:MigrateOnStartup", "true");
            builder.UseSetting("Jwt:Key", ApiFactory.JwtKey);
            builder.UseSetting("FirstAdmin:Email", email);
            builder.UseSetting("FirstAdmin:Password", password);
            builder.UseSetting("Email:WorkerEnabled", "false");
            builder.UseSetting("Reminders:WorkerEnabled", "false");
        }
    }
}
