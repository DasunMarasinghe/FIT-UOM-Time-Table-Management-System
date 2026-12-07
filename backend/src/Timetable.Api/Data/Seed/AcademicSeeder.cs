using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Data;

namespace Timetable.Api.Data.Seed;

/// <summary>
/// Deterministic ids for seed rows, so every teammate's database has the same ids.
/// Example: SeedIds.For("subject:IN2101"), SeedIds.For("batch:IT:2024"), SeedIds.For("semester:2026/2027:1").
/// </summary>
public static class SeedIds
{
    public static Guid For(string key) => new(MD5.HashData(Encoding.UTF8.GetBytes("fit-timetable:" + key)));
}

/// <summary>
/// Development seed data for the academic module: realistic FIT records.
/// Runs at startup in Development (after migrations) and does nothing if departments already exist.
/// Lecturer names are made up; replace with real staff data only with permission.
/// Poya and other holiday dates are approximate: check them against the official university calendar.
/// </summary>
public sealed class AcademicSeeder(ApplicationDbContext db, ILogger<AcademicSeeder> logger)
{
    public async Task SeedAsync(CancellationToken ct = default)
    {
        if (await db.Departments.IgnoreQueryFilters().AnyAsync(ct))
        {
            logger.LogInformation("Academic seed skipped: data already present.");
            return;
        }

        // ---------- Departments ----------
        var departments = new[]
        {
            Dept("IT", "Department of Information Technology"),
            Dept("CM", "Department of Computational Mathematics"),
            Dept("IDS", "Department of Interdisciplinary Studies"),
        }.ToDictionary(d => d.Code);

        // ---------- Degree programmes ----------
        var programmes = new[]
        {
            Programme("IT", "BSc (Hons) in Information Technology", "IT"),
            Programme("ITM", "BSc (Hons) in Information Technology and Management", "IDS"),
            Programme("AI", "BSc (Hons) in Artificial Intelligence", "CM"),
        }.ToDictionary(p => p.Code);

        // ---------- Batches: intakes 2022 to 2025 ----------
        var sizes = new Dictionary<string, int> { ["IT"] = 110, ["ITM"] = 60, ["AI"] = 55 };
        var batches = (
            from p in programmes.Values
            from year in new[] { 2022, 2023, 2024, 2025 }
            select new Batch
            {
                Id = SeedIds.For($"batch:{p.Code}:{year}"),
                Name = $"{p.Code} {year} Batch",
                DegreeProgrammeId = p.Id,
                IntakeYear = year,
                Size = sizes[p.Code],
            }).ToList();

        // ---------- Subjects (semester 1 of each level) ----------
        var subjects = new[]
        {
            // Level 1 (2025 intake)
            Subject("IN1101", "Programming Fundamentals", "IT", 3, 4),
            Subject("IN1111", "Computer Systems Organisation", "IT", 2, 3),
            Subject("IN1121", "Web Design and Development", "IT", 2, 3),
            Subject("CM1111", "Mathematics for Computing I", "CM", 3, 3),
            Subject("IS1101", "Communication Skills", "IDS", 2, 2),
            // Level 2 (2024 intake)
            Subject("IN2101", "Data Structures and Algorithms", "IT", 3, 4),
            Subject("IN2111", "Database Management Systems", "IT", 3, 4),
            Subject("IN2121", "Operating Systems", "IT", 2, 3),
            Subject("CM2111", "Probability and Statistics", "CM", 3, 3),
            Subject("IS2101", "Financial Accounting", "IDS", 2, 2),
            // Level 3 (2023 intake)
            Subject("IN3101", "Software Engineering", "IT", 3, 3),
            Subject("IN3111", "Computer Networks", "IT", 3, 4),
            Subject("IN3121", "Machine Learning", "IT", 3, 4),
            Subject("CM3111", "Operational Research", "CM", 2, 3),
            Subject("IS3101", "Entrepreneurship", "IDS", 2, 2),
            // Level 4 (2022 intake)
            Subject("IN4101", "Information Security", "IT", 3, 3),
            Subject("IN4111", "Cloud Computing", "IT", 3, 3),
            Subject("IN4121", "Human Computer Interaction", "IT", 2, 3),
            Subject("CM4111", "Numerical Methods", "CM", 2, 3),
            Subject("IS4101", "Professional Practice", "IDS", 2, 2),
        };

        // ---------- Semesters ----------
        var s1 = new Semester
        {
            Id = SeedIds.For("semester:2026/2027:1"),
            AcademicYear = "2026/2027",
            Number = 1,
            StartDate = new DateOnly(2026, 11, 2),  // Monday
            EndDate = new DateOnly(2027, 2, 26),    // Friday
            WeekPattern = WeekPattern.Weekly,
            Status = SemesterStatus.Active,
        };
        var s2 = new Semester
        {
            Id = SeedIds.For("semester:2026/2027:2"),
            AcademicYear = "2026/2027",
            Number = 2,
            StartDate = new DateOnly(2027, 3, 15),  // Monday
            EndDate = new DateOnly(2027, 7, 9),     // Friday
            WeekPattern = WeekPattern.Weekly,
            Status = SemesterStatus.Draft,
        };

        // ---------- Calendar events for semester 1 ----------
        var events = new[]
        {
            Event(s1, "Il Full Moon Poya Day", 2026, 11, 24, 2026, 11, 24, CalendarEventType.Holiday),
            Event(s1, "Unduvap Full Moon Poya Day", 2026, 12, 23, 2026, 12, 23, CalendarEventType.Holiday),
            Event(s1, "Christmas Day", 2026, 12, 25, 2026, 12, 25, CalendarEventType.Holiday),
            Event(s1, "Tamil Thai Pongal Day", 2027, 1, 15, 2027, 1, 15, CalendarEventType.Holiday),
            Event(s1, "Duruthu Full Moon Poya Day", 2027, 1, 22, 2027, 1, 22, CalendarEventType.Holiday),
            Event(s1, "National Day", 2027, 2, 4, 2027, 2, 4, CalendarEventType.Holiday),
            Event(s1, "Study week", 2027, 2, 8, 2027, 2, 12, CalendarEventType.StudyWeek),
            Event(s1, "End-semester examinations", 2027, 2, 15, 2027, 2, 26, CalendarEventType.ExamWeek),
        };

        // ---------- Lecturers (fictional names; UserId linked later by Member 1's account seed) ----------
        var lecturers = new[]
        {
            Lecturer("Dr.", "Nadeesha Perera", "IT", 12),
            Lecturer("Dr.", "Kasun Wijesinghe", "IT", 12),
            Lecturer("Prof.", "Anura Jayawardena", "IT", 8),
            Lecturer("Mr.", "Tharindu Silva", "IT", 16),
            Lecturer("Ms.", "Ishara Fernando", "IT", 16),
            Lecturer("Dr.", "Sanduni Rathnayake", "CM", 12),
            Lecturer("Mr.", "Chamath Gunasekara", "CM", 16),
            Lecturer("Ms.", "Dilini Herath", "IDS", 14),
        };

        // ---------- Offerings for semester 1: each batch takes its level's subjects ----------
        var levelByIntake = new Dictionary<int, char> { [2025] = '1', [2024] = '2', [2023] = '3', [2022] = '4' };
        var offerings = (
            from b in batches
            from s in subjects
            where s.Code[2] == levelByIntake[b.IntakeYear]
            select new Offering
            {
                Id = SeedIds.For($"offering:{s1.AcademicYear}:{s1.Number}:{s.Code}:{b.Name}"),
                SemesterId = s1.Id,
                SubjectId = s.Id,
                BatchId = b.Id,
                ExpectedStudents = b.Size,
            }).ToList();

        db.Departments.AddRange(departments.Values);
        db.DegreeProgrammes.AddRange(programmes.Values);
        db.Batches.AddRange(batches);
        db.Subjects.AddRange(subjects);
        db.Semesters.AddRange(s1, s2);
        db.AcademicCalendarEvents.AddRange(events);
        db.Lecturers.AddRange(lecturers);
        db.Offerings.AddRange(offerings);
        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Academic seed added {Departments} departments, {Programmes} programmes, {Batches} batches, {Subjects} subjects, " +
            "2 semesters, {Events} calendar events, {Lecturers} lecturers and {Offerings} offerings.",
            departments.Count, programmes.Count, batches.Count, subjects.Length, events.Length, lecturers.Length, offerings.Count);

        // ----- local helpers -----
        Department Dept(string code, string name) =>
            new() { Id = SeedIds.For($"department:{code}"), Code = code, Name = name };

        DegreeProgramme Programme(string code, string name, string dept) =>
            new() { Id = SeedIds.For($"programme:{code}"), Code = code, Name = name, DepartmentId = departments[dept].Id };

        Subject Subject(string code, string name, string dept, decimal credits, int weeklyHours) =>
            new()
            {
                Id = SeedIds.For($"subject:{code}"), Code = code, Name = name,
                DepartmentId = departments[dept].Id, Credits = credits, WeeklyHours = weeklyHours,
            };

        AcademicCalendarEvent Event(Semester sem, string name, int y1, int m1, int d1, int y2, int m2, int d2, CalendarEventType type) =>
            new()
            {
                Id = SeedIds.For($"event:{sem.AcademicYear}:{sem.Number}:{name}"),
                SemesterId = sem.Id, Name = name, Type = type,
                StartsOn = new DateOnly(y1, m1, d1), EndsOn = new DateOnly(y2, m2, d2),
            };

        Lecturer Lecturer(string title, string name, string dept, int maxHours) =>
            new()
            {
                Id = SeedIds.For($"lecturer:{name}"), Title = title, FullName = name,
                Email = name.ToLowerInvariant().Replace(' ', '.') + "@fit.example.lk",
                DepartmentId = departments[dept].Id, MaxWeeklyHours = maxHours,
            };
    }
}
