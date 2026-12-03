using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Timetable.Api.Data;
using Timetable.Api.Data.Seed;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Halls;
using Timetable.Api.Tests.Timetable;
using Timetable.Domain.Timetable;
using SessionRow = Timetable.Api.Domain.Timetable.Session;

namespace Timetable.Api.Tests.Halls;

/// <summary>Lecturer suggestions for an offering (Member 4). Needs PostgreSQL in Docker.</summary>
public class LecturerSuggestionsApiTests(PostgresApiFactory factory) : IClassFixture<PostgresApiFactory>
{
    private static int _year = 2060;

    /// <summary>A department, subject and semester belonging to one test, with an offering to staff.</summary>
    private sealed record Setup(Department Department, Subject Subject, Semester Semester, Offering Offering);

    private static string Letters() =>
        new(Guid.NewGuid().ToByteArray().Take(6).Select(b => (char)('A' + b % 26)).ToArray());

    private static Semester NewSemester(int year) => new()
    {
        AcademicYear = $"{year}/{year + 1}",
        Number = 1,
        StartDate = new DateOnly(year, 3, 1),
        EndDate = new DateOnly(year, 6, 30),
        Status = SemesterStatus.Draft,
    };

    private static Offering NewOffering(Semester semester, Subject subject) => new()
    {
        Semester = semester,
        Subject = subject,
        BatchId = SeedIds.For("batch:IT:2024"),
        ExpectedStudents = 100,
    };

    private static Lecturer NewLecturer(string name, Guid departmentId, int maxHours = 16) => new()
    {
        FullName = $"{name} {Letters()}",
        Title = "Dr.",
        DepartmentId = departmentId,
        MaxWeeklyHours = maxHours,
    };

    private async Task<Setup> CreateSetupAsync()
    {
        var code = Letters();
        var department = new Department { Code = code, Name = $"Department {code}" };
        var subject = new Subject
        {
            Code = code[..2] + Random.Shared.Next(1000, 9999), Name = "Test subject",
            Department = department, Credits = 3, WeeklyHours = 4,
        };
        var semester = NewSemester(Interlocked.Add(ref _year, 10));
        var offering = NewOffering(semester, subject);

        await SaveAsync(offering);
        return new Setup(department, subject, semester, offering);
    }

    private Task SaveAsync(params object[] entities) => factory.WithDbAsync(async db =>
    {
        db.AddRange(entities);
        await db.SaveChangesAsync();
    });

    /// <summary>An earlier or later offering of the same subject, taught by the lecturer.</summary>
    private Task TaughtAsync(Setup s, Guid lecturerId, int yearsFromNow) => factory.WithDbAsync(async db =>
    {
        var year = s.Semester.StartDate.Year + yearsFromNow;
        var offering = new Offering
        {
            Semester = NewSemester(year), SubjectId = s.Subject.Id,
            BatchId = SeedIds.For("batch:IT:2024"), ExpectedStudents = 100,
        };
        db.Add(new Allocation { Offering = offering, LecturerId = lecturerId, WeeklyHours = 4 });
        await db.SaveChangesAsync();
    });

    private async Task<List<JsonElement>> SuggestionsAsync(Guid offeringId)
    {
        var client = await factory.ClientAsync(
            PostgresApiFactory.CoordinatorEmail, PostgresApiFactory.CoordinatorPassword);
        var response = await client.GetAsync($"/api/v1/offerings/{offeringId}/lecturer-suggestions");
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(response.StatusCode == HttpStatusCode.OK, json.ToString());
        return json.EnumerateArray().ToList();
    }

    private static JsonElement Of(List<JsonElement> list, Lecturer lecturer) =>
        list.Single(x => x.GetProperty("lecturerId").GetGuid() == lecturer.Id);

    private static int Int(JsonElement e, string name) => e.GetProperty(name).GetInt32();

    [Fact]
    public async Task The_lecturer_from_the_subjects_department_ranks_first()
    {
        var s = await CreateSetupAsync();
        var insider = NewLecturer("Insider", s.Department.Id);
        await SaveAsync(insider);

        var list = await SuggestionsAsync(s.Offering.Id);

        Assert.Equal(insider.Id, list[0].GetProperty("lecturerId").GetGuid());
        Assert.Equal(30, Int(list[0], "departmentPoints"));
        Assert.Equal(75, Int(list[0], "score")); // department 30 + availability 25 + capacity 20
        Assert.Equal($"same department, new to {s.Subject.Code}, 16 h free",
            list[0].GetProperty("reason").GetString());
    }

    [Fact]
    public async Task Experience_counts_earlier_semesters_from_allocations_and_the_timetable()
    {
        var s = await CreateSetupAsync();
        var veteran = NewLecturer("Veteran", s.Department.Id);
        await SaveAsync(veteran);

        await TaughtAsync(s, veteran.Id, -1);
        await TaughtAsync(s, veteran.Id, 1); // a later semester is not experience

        // A semester known only from the timetable.
        var older = NewSemester(s.Semester.StartDate.Year - 2);
        await factory.WithDbAsync(async db =>
        {
            db.Add(new SessionRow
            {
                Offering = new Offering
                {
                    Semester = older, SubjectId = s.Subject.Id,
                    BatchId = SeedIds.For("batch:IT:2024"), ExpectedStudents = 100,
                },
                LecturerId = veteran.Id, HallId = SeedIds.For("hall:L1"), DayOfWeek = DayOfWeek.Monday,
                StartTime = new TimeOnly(8, 15), EndTime = new TimeOnly(10, 15),
                SessionType = SessionType.Lecture, Recurrence = Recurrence.Weekly,
            });
            await db.SaveChangesAsync();
        });

        var suggestion = Of(await SuggestionsAsync(s.Offering.Id), veteran);

        Assert.Equal(2, Int(suggestion, "pastSemesters"));
        Assert.Equal(17, Int(suggestion, "experiencePoints"));
    }

    [Fact]
    public async Task A_lecturer_who_would_pass_their_limit_is_listed_last()
    {
        var s = await CreateSetupAsync();
        var busy = NewLecturer("Busy", s.Department.Id, maxHours: 6);
        var other = new Offering
        {
            SemesterId = s.Semester.Id,
            Subject = new Subject
            {
                Code = "ZZ" + Random.Shared.Next(1000, 9999), Name = "Other", DepartmentId = s.Department.Id,
                Credits = 3, WeeklyHours = 3,
            },
            BatchId = SeedIds.For("batch:IT:2024"),
            ExpectedStudents = 100,
        };
        await SaveAsync(busy);
        await SaveAsync(new Allocation { Offering = other, LecturerId = busy.Id, WeeklyHours = 3 });

        var list = await SuggestionsAsync(s.Offering.Id);

        var suggestion = Of(list, busy);
        Assert.True(suggestion.GetProperty("overLimit").GetBoolean());
        Assert.Equal(3, Int(suggestion, "currentWeeklyHours"));
        Assert.Equal("Would have 7 hours a week; the limit is 6.", suggestion.GetProperty("warning").GetString());
        Assert.Equal(busy.Id, list[^1].GetProperty("lecturerId").GetGuid());
    }

    [Fact]
    public async Task Availability_is_used_and_allocated_lecturers_are_left_out()
    {
        var s = await CreateSetupAsync();
        var visitor = NewLecturer("Visitor", s.Department.Id);
        var assigned = NewLecturer("Assigned", s.Department.Id);
        await SaveAsync(visitor, assigned);
        await SaveAsync(
            new LecturerAvailability
            {
                LecturerId = visitor.Id, DayOfWeek = DayOfWeek.Friday, Available = true,
                StartTime = new TimeOnly(13, 15), EndTime = new TimeOnly(14, 15),
            },
            new Allocation { OfferingId = s.Offering.Id, LecturerId = assigned.Id, WeeklyHours = 2 });

        var list = await SuggestionsAsync(s.Offering.Id);

        Assert.Equal(6, Int(Of(list, visitor), "availabilityPoints")); // 1 of 4 hours
        Assert.DoesNotContain(list, x => x.GetProperty("lecturerId").GetGuid() == assigned.Id);
    }

    [Fact]
    public async Task Only_coordinators_and_admins_see_suggestions()
    {
        var s = await CreateSetupAsync();
        var url = $"/api/v1/offerings/{s.Offering.Id}/lecturer-suggestions";

        var student = await factory.ClientAsync(
            PostgresApiFactory.StudentEmail, PostgresApiFactory.StudentPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync(url)).StatusCode);

        var admin = await factory.ClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.GetAsync($"/api/v1/offerings/{Guid.NewGuid()}/lecturer-suggestions")).StatusCode);
    }
}
