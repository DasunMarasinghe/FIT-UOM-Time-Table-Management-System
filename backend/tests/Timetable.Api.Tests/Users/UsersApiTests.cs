using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Timetable.Api.Contracts.Auth;
using Timetable.Api.Data;
using Timetable.Api.Data.Seed;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Tests.Users;

/// <summary>Users &amp; Access: only an admin can list and create accounts.</summary>
public class UsersApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string Users = "/api/v1/users";
    private static readonly Guid ItBatch2024 = SeedIds.For("batch:IT:2024");

    public async Task InitializeAsync()
    {
        // Batches for the student tests (does nothing after the first run).
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AcademicSeeder>().SeedAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<HttpClient> SignedInAsync(string email, string password)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);
        return client;
    }

    private Task<HttpClient> AdminAsync() => SignedInAsync(ApiFactory.AdminEmail, ApiFactory.AdminPassword);

    private static string NewEmail() => $"kamal-{Guid.NewGuid():N}@test.local";

    private static object Student(string email, string password = "Student123", Guid? batchId = null) => new
    {
        email,
        fullName = "Kamal Perera",
        password,
        roles = new[] { Roles.Student },
        batchId = batchId ?? ItBatch2024,
    };

    private static async Task<JsonElement> Problem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(response.StatusCode == status, $"{response.StatusCode}: {body}");
        Assert.Equal(code, body.GetProperty("code").GetString());
        return body;
    }

    [Fact]
    public async Task Email_sort_applies_before_paging()
    {
        var admin = await AdminAsync();
        var prefix = $"paging{Guid.NewGuid():N}";
        foreach (var suffix in new[] { "b", "a" })
        {
            var created = await admin.PostAsJsonAsync(Users, Student($"{prefix}{suffix}@test.local"));
            created.EnsureSuccessStatusCode();
        }

        var result = await admin.GetFromJsonAsync<JsonElement>(
            $"{Users}?search={prefix}&sort=email&pageSize=1&page=2");
        Assert.Equal(2, result.GetProperty("total").GetInt32());
        Assert.Equal($"{prefix}b@test.local", result.GetProperty("items")[0].GetProperty("email").GetString());
    }

    [Fact]
    public async Task An_admin_creates_a_student_who_can_then_sign_in_and_see_their_batch()
    {
        var admin = await AdminAsync();
        var email = NewEmail();

        var response = await admin.PostAsJsonAsync(Users, Student(email));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(email, created.GetProperty("email").GetString());
        Assert.Equal("IT 2024 Batch", created.GetProperty("batchName").GetString());
        Assert.Equal(Roles.Student, created.GetProperty("roles")[0].GetString());

        // The new student signs in with their own password.
        var student = await SignedInAsync(email, "Student123");
        var profile = await student.GetFromJsonAsync<JsonElement>("/api/v1/student/profile");
        Assert.Equal("Kamal Perera", profile.GetProperty("fullName").GetString());
        Assert.Equal(ItBatch2024, profile.GetProperty("batchId").GetGuid());
    }

    [Fact]
    public async Task The_list_shows_new_students_and_filters_by_role_and_search()
    {
        var admin = await AdminAsync();
        var email = NewEmail();
        (await admin.PostAsJsonAsync(Users, Student(email))).EnsureSuccessStatusCode();

        var students = await admin.GetFromJsonAsync<JsonElement>($"{Users}?role=Student&pageSize=100");
        var rows = students.GetProperty("items").EnumerateArray().ToList();
        Assert.Contains(rows, r => r.GetProperty("email").GetString() == email);
        Assert.All(rows, r => Assert.Contains("Student", r.GetProperty("roles").EnumerateArray().Select(x => x.GetString())));
        Assert.DoesNotContain(rows, r => r.GetProperty("email").GetString() == ApiFactory.AdminEmail);

        var search = await admin.GetFromJsonAsync<JsonElement>($"{Users}?search={email[..20].ToUpperInvariant()}");
        var found = Assert.Single(search.GetProperty("items").EnumerateArray());
        Assert.Equal("IT 2024 Batch", found.GetProperty("batchName").GetString());
    }

    [Fact]
    public async Task A_student_needs_a_batch_that_exists()
    {
        var admin = await AdminAsync();

        var missing = await admin.PostAsJsonAsync(Users, new
        {
            email = NewEmail(), fullName = "No Batch", password = "Student123", roles = new[] { Roles.Student },
        });
        var body = await Problem(missing, HttpStatusCode.BadRequest, "VALIDATION");
        Assert.Equal("Choose the student's batch.", body.GetProperty("errors").GetProperty("BatchId")[0].GetString());

        var unknown = await admin.PostAsJsonAsync(Users, Student(NewEmail(), batchId: Guid.NewGuid()));
        await Problem(unknown, HttpStatusCode.BadRequest, "VALIDATION");
    }

    [Fact]
    public async Task A_weak_password_is_rejected_with_the_reasons()
    {
        var admin = await AdminAsync();

        var response = await admin.PostAsJsonAsync(Users, Student(NewEmail(), password: "weak"));

        var body = await Problem(response, HttpStatusCode.BadRequest, "VALIDATION");
        Assert.True(body.GetProperty("errors").GetProperty("password").GetArrayLength() > 0);
    }

    [Fact]
    public async Task An_email_can_only_be_used_once()
    {
        var admin = await AdminAsync();
        var email = NewEmail();
        (await admin.PostAsJsonAsync(Users, Student(email))).EnsureSuccessStatusCode();

        var again = await admin.PostAsJsonAsync(Users, Student(email.ToUpperInvariant()));

        await Problem(again, HttpStatusCode.Conflict, "DUPLICATE");
    }

    [Fact]
    public async Task An_unknown_role_is_rejected()
    {
        var admin = await AdminAsync();

        var response = await admin.PostAsJsonAsync(Users, new
        {
            email = NewEmail(), fullName = "Someone", password = "Student123", roles = new[] { "SuperUser" },
        });

        await Problem(response, HttpStatusCode.BadRequest, "VALIDATION");
    }

    [Fact]
    public async Task A_student_cannot_list_or_create_users()
    {
        var admin = await AdminAsync();
        var email = NewEmail();
        (await admin.PostAsJsonAsync(Users, Student(email))).EnsureSuccessStatusCode();
        var student = await SignedInAsync(email, "Student123");

        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync(Users)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await student.PostAsJsonAsync(Users, Student(NewEmail()))).StatusCode);
    }

    [Fact]
    public async Task Anonymous_callers_get_401()
    {
        var response = await factory.CreateClient().GetAsync(Users);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ---------- Lecturer accounts linked to lecturer records ----------
    // Each test uses its own seeded lecturer, because the database is shared by the tests in this class.

    private static Guid SeededLecturer(string name) => SeedIds.For($"lecturer:{name}");

    private static object Lecturer(string email, Guid? lecturerId) => new
    {
        email, fullName = "Lecturer Account", password = "Lecturer123", roles = new[] { Roles.Lecturer }, lecturerId,
    };

    private async Task<JsonElement> ListedAsync(HttpClient admin, string email)
    {
        var page = await admin.GetFromJsonAsync<JsonElement>($"{Users}?search={email}");
        return Assert.Single(page.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task A_lecturer_account_created_with_a_lecturer_record_is_linked_to_it()
    {
        var admin = await AdminAsync();
        var email = NewEmail();
        var lecturerId = SeededLecturer("Ishara Fernando");

        var response = await admin.PostAsJsonAsync(Users, Lecturer(email, lecturerId));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(lecturerId, created.GetProperty("lecturerId").GetGuid());
        Assert.Equal("Ishara Fernando", created.GetProperty("lecturerName").GetString());

        var listed = await ListedAsync(admin, email);
        Assert.Equal(lecturerId, listed.GetProperty("lecturerId").GetGuid());
    }

    [Fact]
    public async Task A_lecturer_record_can_only_have_one_account()
    {
        var admin = await AdminAsync();
        var lecturerId = SeededLecturer("Chamath Gunasekara");
        (await admin.PostAsJsonAsync(Users, Lecturer(NewEmail(), lecturerId))).EnsureSuccessStatusCode();

        // Creating a second account for it is a validation error...
        var second = await admin.PostAsJsonAsync(Users, Lecturer(NewEmail(), lecturerId));
        var body = await Problem(second, HttpStatusCode.BadRequest, "VALIDATION");
        Assert.Equal("This lecturer already has an account.",
            body.GetProperty("errors").GetProperty("LecturerId")[0].GetString());

        // ...and so is linking an existing account to it.
        var other = await (await admin.PostAsJsonAsync(Users, Lecturer(NewEmail(), null)))
            .Content.ReadFromJsonAsync<JsonElement>();
        var link = await admin.PutAsJsonAsync($"{Users}/{other.GetProperty("id").GetString()}/lecturer",
            new { lecturerId });
        await Problem(link, HttpStatusCode.Conflict, "LECTURER_LINKED");
    }

    [Fact]
    public async Task An_admin_links_moves_and_unlinks_an_existing_lecturer_account()
    {
        var admin = await AdminAsync();
        var email = NewEmail();
        var created = await (await admin.PostAsJsonAsync(Users, Lecturer(email, null)))
            .Content.ReadFromJsonAsync<JsonElement>();
        var link = $"{Users}/{created.GetProperty("id").GetString()}/lecturer";
        Assert.Equal(JsonValueKind.Null, created.GetProperty("lecturerId").ValueKind);

        var first = SeededLecturer("Dilini Herath");
        var linked = await admin.PutAsJsonAsync(link, new { lecturerId = first });
        Assert.Equal(HttpStatusCode.OK, linked.StatusCode);
        Assert.Equal("Dilini Herath",
            (await linked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("lecturerName").GetString());

        // Moving to another record frees the first one.
        var second = SeededLecturer("Anura Jayawardena");
        (await admin.PutAsJsonAsync(link, new { lecturerId = second })).EnsureSuccessStatusCode();
        Assert.Equal(second, (await ListedAsync(admin, email)).GetProperty("lecturerId").GetGuid());
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.Null((await db.Lecturers.FindAsync(first))!.UserId);
        }

        var unlinked = await admin.PutAsJsonAsync(link, new { lecturerId = (Guid?)null });
        Assert.Equal(HttpStatusCode.OK, unlinked.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await ListedAsync(admin, email)).GetProperty("lecturerId").ValueKind);
    }

    [Fact]
    public async Task Only_lecturer_accounts_can_be_linked_and_unknown_ids_are_404()
    {
        var admin = await AdminAsync();
        var student = await (await admin.PostAsJsonAsync(Users, Student(NewEmail())))
            .Content.ReadFromJsonAsync<JsonElement>();

        var notLecturer = await admin.PutAsJsonAsync($"{Users}/{student.GetProperty("id").GetString()}/lecturer",
            new { lecturerId = SeededLecturer("Nadeesha Perera") });
        await Problem(notLecturer, HttpStatusCode.Conflict, "NOT_A_LECTURER");

        var noUser = await admin.PutAsJsonAsync($"{Users}/no-such-user/lecturer",
            new { lecturerId = SeededLecturer("Nadeesha Perera") });
        await Problem(noUser, HttpStatusCode.NotFound, "NOT_FOUND");

        var lecturer = await (await admin.PostAsJsonAsync(Users, Lecturer(NewEmail(), null)))
            .Content.ReadFromJsonAsync<JsonElement>();
        var noRecord = await admin.PutAsJsonAsync($"{Users}/{lecturer.GetProperty("id").GetString()}/lecturer",
            new { lecturerId = Guid.NewGuid() });
        await Problem(noRecord, HttpStatusCode.NotFound, "NOT_FOUND");
    }

    // ---------- Student representatives, index numbers, editing, deactivating and deleting ----------

    private static int _nextIndex = Random.Shared.Next(1000, 8000);

    private static string NewIndexNumber() => $"24{Interlocked.Increment(ref _nextIndex):0000}K";

    private static async Task<JsonElement> CreateAsync(HttpClient admin, object user)
    {
        var response = await admin.PostAsJsonAsync(Users, user);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(response.StatusCode == HttpStatusCode.Created, $"{response.StatusCode}: {body}");
        return body;
    }

    private static string IdOf(JsonElement user) => user.GetProperty("id").GetString()!;

    [Fact]
    public async Task A_student_representative_gets_a_batch_and_sees_its_timetable()
    {
        var admin = await AdminAsync();
        var email = NewEmail();
        object Rep(Guid? batchId) => new { email, fullName = "Nimali Rep", password = "Student123", roles = new[] { Roles.StudentRep }, batchId };

        var missing = await Problem(await admin.PostAsJsonAsync(Users, Rep(null)), HttpStatusCode.BadRequest, "VALIDATION");
        Assert.Equal("Choose the student's batch.", missing.GetProperty("errors").GetProperty("BatchId")[0].GetString());

        var created = await CreateAsync(admin, Rep(ItBatch2024));
        Assert.Equal("IT 2024 Batch", created.GetProperty("batchName").GetString());

        var rep = await SignedInAsync(email, "Student123");
        var profile = await rep.GetFromJsonAsync<JsonElement>("/api/v1/student/profile");
        Assert.Equal(ItBatch2024, profile.GetProperty("batchId").GetGuid());
    }

    [Fact]
    public async Task An_index_number_is_checked_stored_in_capitals_and_used_once()
    {
        var admin = await AdminAsync();
        var index = NewIndexNumber();
        object With(string indexNumber) => new
        {
            email = NewEmail(), fullName = "Kamal Perera", password = "Student123", roles = new[] { Roles.Student },
            batchId = ItBatch2024, indexNumber,
        };

        var created = await CreateAsync(admin, With($" {index.ToLowerInvariant()} "));
        Assert.Equal(index, created.GetProperty("indexNumber").GetString());

        await Problem(await admin.PostAsJsonAsync(Users, With(index)), HttpStatusCode.Conflict, "INDEX_NUMBER_USED");
        var bad = await Problem(await admin.PostAsJsonAsync(Users, With("12345")), HttpStatusCode.BadRequest, "VALIDATION");
        Assert.True(bad.GetProperty("errors").TryGetProperty("IndexNumber", out _));

        var search = await admin.GetFromJsonAsync<JsonElement>($"{Users}?search={index}");
        Assert.Equal(IdOf(created), IdOf(Assert.Single(search.GetProperty("items").EnumerateArray())));
    }

    [Fact]
    public async Task An_admin_edits_a_student_and_can_save_without_changing_the_index_number()
    {
        var admin = await AdminAsync();
        var email = NewEmail();
        var id = IdOf(await CreateAsync(admin, Student(email)));
        var index = NewIndexNumber();
        var aiBatch = SeedIds.For("batch:ITM:2024");
        var edit = new { fullName = "Kamal R. Perera", roles = new[] { Roles.Student }, batchId = aiBatch, indexNumber = index };

        for (var i = 0; i < 2; i++)
        {
            var saved = await admin.PutAsJsonAsync($"{Users}/{id}", edit);
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        }

        var listed = await ListedAsync(admin, email);
        Assert.Equal("Kamal R. Perera", listed.GetProperty("fullName").GetString());
        Assert.Equal(aiBatch, listed.GetProperty("batchId").GetGuid());
        Assert.Equal(index, listed.GetProperty("indexNumber").GetString());

        await Problem(await admin.PutAsJsonAsync($"{Users}/no-such-user", edit with { indexNumber = NewIndexNumber() }),
            HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task A_new_role_works_at_once_and_unlinks_the_lecturer_record()
    {
        var admin = await AdminAsync();
        var email = NewEmail();
        var lecturerId = SeededLecturer("Tharindu Silva");
        var id = IdOf(await CreateAsync(admin, Lecturer(email, lecturerId)));
        var person = await SignedInAsync(email, "Lecturer123");
        Assert.Equal(HttpStatusCode.Forbidden, (await person.GetAsync(Users)).StatusCode);

        var saved = await admin.PutAsJsonAsync($"{Users}/{id}", new { fullName = "Now Admin", roles = new[] { Roles.Admin } });

        var body = await saved.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal([Roles.Admin], body.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
        Assert.Equal(JsonValueKind.Null, body.GetProperty("lecturerId").ValueKind);
        // The same token now carries the new role.
        Assert.Equal(HttpStatusCode.OK, (await person.GetAsync(Users)).StatusCode);
    }

    [Fact]
    public async Task A_deactivated_account_is_signed_out_at_once_and_can_be_reactivated()
    {
        var admin = await AdminAsync();
        var email = NewEmail();
        var id = IdOf(await CreateAsync(admin, Student(email)));
        var student = await SignedInAsync(email, "Student123");
        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync("/api/auth/me")).StatusCode);
        Task<HttpResponseMessage> SignInAsync() =>
            factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { email, password = "Student123" });

        var off = await admin.PutAsJsonAsync($"{Users}/{id}/active", new { active = false });
        Assert.False((await off.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("isActive").GetBoolean());
        Assert.Equal(HttpStatusCode.Unauthorized, (await student.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignInAsync()).StatusCode);

        var on = await admin.PutAsJsonAsync($"{Users}/{id}/active", new { active = true });
        Assert.True((await on.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("isActive").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await SignInAsync()).StatusCode);
    }

    [Fact]
    public async Task An_unused_account_can_be_deleted_and_its_email_used_again()
    {
        var admin = await AdminAsync();
        var email = NewEmail();
        var id = IdOf(await CreateAsync(admin, Student(email)));

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"{Users}/{id}")).StatusCode);

        await Problem(await admin.DeleteAsync($"{Users}/{id}"), HttpStatusCode.NotFound, "NOT_FOUND");
        await CreateAsync(admin, Student(email));
    }

    [Fact]
    public async Task Admins_cannot_take_away_their_own_access()
    {
        var admin = await AdminAsync();
        var me = IdOf(await admin.GetFromJsonAsync<JsonElement>("/api/auth/me"));

        await Problem(await admin.PutAsJsonAsync($"{Users}/{me}", new { fullName = "Me", roles = new[] { Roles.Lecturer } }),
            HttpStatusCode.Conflict, "OWN_ACCOUNT");
        await Problem(await admin.PutAsJsonAsync($"{Users}/{me}/active", new { active = false }),
            HttpStatusCode.Conflict, "OWN_ACCOUNT");
        await Problem(await admin.DeleteAsync($"{Users}/{me}"), HttpStatusCode.Conflict, "OWN_ACCOUNT");
    }

    [Fact]
    public async Task Only_admins_can_change_accounts()
    {
        var admin = await AdminAsync();
        var email = NewEmail();
        var id = IdOf(await CreateAsync(admin, Student(email)));
        var student = await SignedInAsync(email, "Student123");

        Assert.Equal(HttpStatusCode.Forbidden,
            (await student.PutAsJsonAsync($"{Users}/{id}", new { fullName = "X", roles = new[] { Roles.Admin } })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await student.PutAsJsonAsync($"{Users}/{id}/active", new { active = true })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.DeleteAsync($"{Users}/{id}")).StatusCode);
    }

    // ---------- Several roles, university addresses ----------

    private static IEnumerable<string?> RolesOf(JsonElement user) =>
        user.GetProperty("roles").EnumerateArray().Select(r => r.GetString());

    [Fact]
    public async Task One_person_can_have_several_staff_roles_and_lose_one_again()
    {
        var admin = await AdminAsync();
        var email = NewEmail();
        var created = await CreateAsync(admin, new
        {
            email, fullName = "Lecturer Admin", password = "Lecturer123", roles = new[] { Roles.Lecturer, Roles.Admin },
        });
        Assert.Equal([Roles.Admin, Roles.Lecturer], RolesOf(created));
        var person = await SignedInAsync(email, "Lecturer123");
        Assert.Equal(HttpStatusCode.OK, (await person.GetAsync(Users)).StatusCode);

        // They may add a role to themselves, but not remove Administrator.
        var url = $"{Users}/{IdOf(created)}";
        var added = await person.PutAsJsonAsync(url,
            new { fullName = "Lecturer Admin", roles = new[] { Roles.Admin, Roles.Lecturer, Roles.Coordinator } });
        Assert.Equal(HttpStatusCode.OK, added.StatusCode);
        await Problem(await person.PutAsJsonAsync(url, new { fullName = "Lecturer Admin", roles = new[] { Roles.Lecturer } }),
            HttpStatusCode.Conflict, "OWN_ACCOUNT");

        var changed = await admin.PutAsJsonAsync(url, new { fullName = "Lecturer Admin", roles = new[] { Roles.Lecturer } });
        Assert.Equal([Roles.Lecturer], RolesOf(await changed.Content.ReadFromJsonAsync<JsonElement>()));
        Assert.Equal(HttpStatusCode.Forbidden, (await person.GetAsync(Users)).StatusCode);
    }

    [Fact]
    public async Task A_representative_is_also_a_student_and_students_cannot_be_staff()
    {
        var admin = await AdminAsync();
        object With(params string[] roles) => new
        {
            email = NewEmail(), fullName = "Nimali Rep", password = "Student123", roles, batchId = ItBatch2024,
        };

        Assert.Equal([Roles.Student, Roles.StudentRep], RolesOf(await CreateAsync(admin, With(Roles.StudentRep))));

        foreach (var roles in new[] { [], new[] { Roles.Student, Roles.Lecturer } })
        {
            var problem = await Problem(await admin.PostAsJsonAsync(Users, With(roles)), HttpStatusCode.BadRequest, "VALIDATION");
            Assert.True(problem.GetProperty("errors").TryGetProperty("Roles", out _));
        }
    }

    [Theory]
    [InlineData("exampleab24@uom.lk", true)]
    [InlineData("dean-it@UOM.lk", true)]
    [InlineData("someone@gmail.com", false)]
    [InlineData("someone@notuom.lk", false)]
    [InlineData("someone@uom.lk.example", false)]
    public async Task New_accounts_need_a_university_address(string email, bool allowed)
    {
        await using var app = factory.WithWebHostBuilder(b => b.UseSetting("Accounts:EmailDomain", "uom.lk"));
        var admin = app.CreateClient();
        admin.DefaultRequestHeaders.Authorization = (await AdminAsync()).DefaultRequestHeaders.Authorization;

        var response = await admin.PostAsJsonAsync(Users,
            new { email, fullName = "Someone", password = "Lecturer123", roles = new[] { Roles.Lecturer } });

        if (allowed)
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return;
        }
        var problem = await Problem(response, HttpStatusCode.BadRequest, "VALIDATION");
        Assert.Contains("@uom.lk", problem.GetProperty("errors").GetProperty("Email")[0].GetString());
    }
}
