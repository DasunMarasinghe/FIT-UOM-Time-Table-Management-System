using Microsoft.EntityFrameworkCore;
using Timetable.Api.Contracts.Timetable;
using Timetable.Api.Services.Timetable;
using Timetable.Domain.Timetable;
using Timetable.Api.Data;

namespace Timetable.Api.Data.Seed;

/// <summary>
/// Development only: a sample weekly timetable for the development student's batch (IT 2024),
/// so the student dashboard has classes to show. Sessions go through SessionService, so the
/// dated classes and clash checks are the real ones. Does nothing if the batch already has sessions.
/// </summary>
public sealed class StudentTimetableSeeder(
    ApplicationDbContext db,
    SessionService sessions,
    ILogger<StudentTimetableSeeder> logger)
{
    private const string BatchName = "IT 2024 Batch";
    private const string SemesterKey = "2026/2027:1";

    public async Task SeedAsync(CancellationToken ct = default)
    {
        var batchId = DbSeeder.DevStudentBatchId;

        if (!await db.Batches.AnyAsync(b => b.Id == batchId, ct) ||
            await db.Sessions.AnyAsync(s => s.Offering.BatchId == batchId, ct))
        {
            return;
        }

        var plan = new[]
        {
            Class("IN2101", "Nadeesha Perera", DayOfWeek.Monday, 8, 15, 10, 15, SessionType.Lecture, "hall:L1"),
            Class("IN2111", "Kasun Wijesinghe", DayOfWeek.Monday, 13, 15, 15, 15, SessionType.Lecture, "hall:L2"),
            Class("IN2121", "Tharindu Silva", DayOfWeek.Tuesday, 10, 30, 12, 30, SessionType.Lecture, "hall:L1"),
            Class("CM2111", "Sanduni Rathnayake", DayOfWeek.Wednesday, 8, 15, 10, 15, SessionType.Lecture, "hall:L3"),
            Class("IN2101", "Ishara Fernando", DayOfWeek.Thursday, 8, 15, 10, 15, SessionType.Lab, "hall:LAB1"),
            Class("IN2111", "Kasun Wijesinghe", DayOfWeek.Thursday, 13, 15, 15, 15, SessionType.Tutorial, "hall:L2"),
            Class("IS2101", "Dilini Herath", DayOfWeek.Friday, 10, 30, 12, 30, SessionType.Lecture, "hall:L3"),
        };

        var created = 0;
        foreach (var request in plan)
        {
            try
            {
                var outcome = await sessions.CreateAsync(request, ct);
                if (outcome.Saved is not null) created++;
                else logger.LogWarning("Sample session for {Offering} clashed; skipped.", request.OfferingId);
            }
            catch (Common.Errors.ApiException ex)
            {
                // e.g. no future teaching dates left in the semester.
                logger.LogWarning("Sample session skipped: {Message}", ex.Message);
            }
        }

        logger.LogInformation("Added {Count} sample sessions for {Batch}.", created, BatchName);
    }

    private static SessionRequest Class(
        string subjectCode, string lecturer, DayOfWeek day,
        int startHour, int startMinute, int endHour, int endMinute,
        SessionType type, string hallKey) =>
        new(
            OfferingId: SeedIds.For($"offering:{SemesterKey}:{subjectCode}:{BatchName}"),
            LecturerId: SeedIds.For($"lecturer:{lecturer}"),
            HallId: SeedIds.For(hallKey),
            DayOfWeek: day,
            StartTime: new TimeOnly(startHour, startMinute),
            EndTime: new TimeOnly(endHour, endMinute),
            SessionType: type);
}
