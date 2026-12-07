using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Contracts.Academic;
using Timetable.Api.Data;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Halls;
using Timetable.Application.Timetable.Clashes;
using Timetable.Application.Timetable.Generation;
using Timetable.Domain.Timetable;
using OccurrenceRow = Timetable.Api.Domain.Timetable.Occurrence;
using SessionRow = Timetable.Api.Domain.Timetable.Session;

namespace Timetable.Api.Services.Academic;

/// <summary>
/// Semester rollover: builds next year's timetable from this year's, so the coordinator starts
/// from a draft instead of an empty grid.
///
/// Inside one transaction it copies, into a DRAFT and empty target semester:
/// <list type="number">
/// <item>offerings, moving each batch on to the next intake (the 2025 batch takes what the 2024 batch had);</item>
/// <item>allocations, for lecturers who are still active (not deleted);</item>
/// <item>regular weekly sessions (same day, time and hall), generating their classes on the target
///   semester's calendar and checking each one with the clash checker.</item>
/// </list>
/// A session whose classes no longer fit is still copied, but without classes, and is reported;
/// the target semester cannot be activated until those are fixed. Nothing goes live. Any failure
/// rolls everything back.
/// </summary>
public sealed class RolloverService(
    ApplicationDbContext db,
    OccurrenceGenerator generator,
    IClashService clashes,
    TimeProvider clock)
{
    public async Task<RolloverReport> RolloverAsync(Guid sourceId, RolloverRequest request, CancellationToken ct)
    {
        var targetId = request.TargetSemesterId;
        if (sourceId == targetId)
            throw new ConflictException("INVALID_ROLLOVER", "Invalid rollover", "A semester cannot be rolled over into itself.");

        var source = await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sourceId, ct)
                     ?? throw new NotFoundException("Semester", sourceId);
        var target = await db.Semesters.AsNoTracking().FirstOrDefaultAsync(s => s.Id == targetId, ct)
                     ?? throw new NotFoundException("Semester", targetId);

        if (target.Status != SemesterStatus.Draft)
            throw new ConflictException("TARGET_NOT_DRAFT", "Target is not a draft",
                $"Semester {target.AcademicYear} S{target.Number} is {target.Status.ToString().ToUpperInvariant()}. " +
                "Rollover only fills a DRAFT semester.");

        if (await db.Offerings.AnyAsync(o => o.SemesterId == targetId, ct))
            throw new ConflictException("TARGET_NOT_EMPTY", "Target is not empty",
                $"Semester {target.AcademicYear} S{target.Number} already has offerings. Rollover only fills an empty semester.");

        var yearShift = StartYear(target.AcademicYear) - StartYear(source.AcademicYear);
        if (yearShift < 0)
            throw new ConflictException("INVALID_ROLLOVER", "Invalid rollover",
                "The target semester is in an earlier academic year than the source.");

        var skipped = new List<RolloverSkip>();
        var clashList = new List<RolloverClash>();

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // ---------- 1. Offerings, with batches moved on to the next intake ----------
        var sourceOfferings = await db.Offerings.AsNoTracking()
            .Where(o => o.SemesterId == sourceId)
            .Select(o => new
            {
                o.Id, o.SubjectId, SubjectCode = o.Subject.Code,
                BatchName = o.Batch.Name, o.Batch.DegreeProgrammeId, o.Batch.IntakeYear,
                ProgrammeCode = o.Batch.DegreeProgramme.Code
            })
            .OrderBy(o => o.SubjectCode).ThenBy(o => o.BatchName)
            .ToListAsync(ct);

        var batches = await db.Batches.AsNoTracking()
            .Select(b => new { b.Id, b.Name, b.DegreeProgrammeId, b.IntakeYear, b.Size })
            .ToListAsync(ct);

        var newOfferings = new Dictionary<Guid, (Offering Offering, string Label, string SubjectCode)>();
        foreach (var o in sourceOfferings)
        {
            var batch = batches.FirstOrDefault(b =>
                b.DegreeProgrammeId == o.DegreeProgrammeId && b.IntakeYear == o.IntakeYear + yearShift);
            if (batch is null)
            {
                skipped.Add(new RolloverSkip("OFFERING", $"{o.SubjectCode} for {o.BatchName}",
                    $"There is no {o.ProgrammeCode} {o.IntakeYear + yearShift} batch."));
                continue;
            }

            var offering = new Offering
            {
                SemesterId = targetId, SubjectId = o.SubjectId, BatchId = batch.Id, ExpectedStudents = batch.Size
            };
            db.Offerings.Add(offering);
            newOfferings[o.Id] = (offering, $"{o.SubjectCode} for {batch.Name}", o.SubjectCode);
        }

        // ---------- 2. Allocations, only for lecturers who are still active ----------
        var activeLecturers = (await db.Lecturers.AsNoTracking().Select(l => l.Id).ToListAsync(ct)).ToHashSet();
        var sourceAllocations = await db.Allocations.AsNoTracking()
            .IgnoreQueryFilters()
            .Where(a => a.DeletedAt == null && a.Offering.SemesterId == sourceId)
            .Select(a => new
            {
                a.OfferingId, a.LecturerId, a.WeeklyHours, a.Role,
                LecturerName = (a.Lecturer.Title + " " + a.Lecturer.FullName).Trim()
            })
            .ToListAsync(ct);

        var allocated = new HashSet<(Guid OfferingId, Guid LecturerId)>();
        foreach (var a in sourceAllocations)
        {
            if (!newOfferings.TryGetValue(a.OfferingId, out var copy)) continue; // offering already reported

            if (!activeLecturers.Contains(a.LecturerId))
            {
                skipped.Add(new RolloverSkip("ALLOCATION", $"{a.LecturerName} for {copy.Label}",
                    "The lecturer is no longer active."));
                continue;
            }

            db.Allocations.Add(new Allocation
            {
                OfferingId = copy.Offering.Id, LecturerId = a.LecturerId, WeeklyHours = a.WeeklyHours, Role = a.Role
            });
            allocated.Add((copy.Offering.Id, a.LecturerId));
        }

        await db.SaveChangesAsync(ct);

        // ---------- 3. Sessions, with classes generated on the new calendar ----------
        var activeHalls = (await db.Halls.AsNoTracking().Select(h => h.Id).ToListAsync(ct)).ToHashSet();
        var sourceSessions = await db.Sessions.AsNoTracking()
            .Where(s => s.Offering.SemesterId == sourceId)
            .OrderBy(s => s.Offering.Subject.Code).ThenBy(s => s.DayOfWeek).ThenBy(s => s.StartTime)
            .ToListAsync(ct);

        var now = clock.GetUtcNow();
        int sessionsCopied = 0, classesCreated = 0;

        foreach (var s in sourceSessions)
        {
            if (!newOfferings.TryGetValue(s.OfferingId, out var copy)) continue; // offering already reported

            var item = $"{copy.Label}, {s.DayOfWeek} {s.StartTime:HH\\:mm}–{s.EndTime:HH\\:mm}";
            var reason =
                s.Source != SessionSource.Timetable ? $"{s.Source.ToString().ToUpperInvariant()} classes are one-off and are not copied." :
                s.Recurrence == Recurrence.Once ? "One-off (ONCE) classes are not copied." :
                !allocated.Contains((copy.Offering.Id, s.LecturerId)) ? "Its lecturer was not copied to the new offering." :
                !activeHalls.Contains(s.HallId) ? "Its hall no longer exists." :
                null;
            if (reason is not null)
            {
                skipped.Add(new RolloverSkip("SESSION", item, reason));
                continue;
            }

            var row = new SessionRow
            {
                OfferingId = copy.Offering.Id, LecturerId = s.LecturerId, HallId = s.HallId,
                DayOfWeek = s.DayOfWeek, StartTime = s.StartTime, EndTime = s.EndTime,
                SessionType = s.SessionType, Recurrence = s.Recurrence, Source = SessionSource.Timetable,
                IsOnline = s.IsOnline, GroupNumber = s.GroupNumber,
            };

            IReadOnlyList<Occurrence> classes;
            try
            {
                var pattern = new Session(row.Id, row.OfferingId, row.LecturerId, row.HallId, row.DayOfWeek,
                    row.StartTime, row.EndTime, row.SessionType, row.Recurrence, row.Source, null, row.IsOnline,
                    row.GroupNumber);
                classes = (await generator.GenerateAsync(
                        pattern, new SessionContext(targetId, copy.Offering.BatchId, row.LecturerId), ct))
                    .Where(c => c.StartsAt > now)
                    .ToList();
            }
            catch (ArgumentException e)
            {
                skipped.Add(new RolloverSkip("SESSION", item, e.Message.Split(" (Parameter")[0]));
                continue;
            }

            db.Sessions.Add(row);
            sessionsCopied++;

            if (classes.Count == 0)
            {
                clashList.Add(new RolloverClash(row.Id, item, ["The pattern gives no future teaching dates in the new semester."]));
                await db.SaveChangesAsync(ct);
                continue;
            }

            var proposed = classes.Select(c => new ProposedClass
            {
                SubjectCode = copy.SubjectCode,
                HallId = c.HallId,
                LecturerId = c.LecturerId,
                BatchId = c.BatchId,
                StartsAt = c.StartsAt,
                EndsAt = c.EndsAt,
                ExpectedStudents = copy.Offering.ExpectedStudents,
                GroupNumber = c.GroupNumber,
                IsOnline = c.IsOnline,
            }).ToList();

            var result = await clashes.CheckAsync(new ClashCheckRequest(proposed), ct);
            if (result.HasHardClashes)
            {
                // Copied without classes; the coordinator moves it, then its classes are generated.
                var problems = result.HardClashes.Select(c => c.Message).Distinct().Take(3).ToList();
                clashList.Add(new RolloverClash(row.Id, item, problems));
            }
            else
            {
                db.Occurrences.AddRange(classes.Select(c => new OccurrenceRow
                {
                    SessionId = row.Id, Date = c.Date,
                    StartsAt = c.StartsAt.ToUniversalTime(), EndsAt = c.EndsAt.ToUniversalTime(),
                    HallId = c.HallId, LecturerId = c.LecturerId, BatchId = c.BatchId,
                    GroupNumber = c.GroupNumber, IsOnline = c.IsOnline, Status = OccurrenceStatus.Scheduled,
                }));
                classesCreated += classes.Count;
            }

            // Saved one session at a time, so the next clash check sees these classes.
            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);

        return new RolloverReport(sourceId, targetId, yearShift, newOfferings.Count, allocated.Count,
            sessionsCopied, classesCreated, skipped, clashList);
    }

    /// <summary>"2026/2027" → 2026.</summary>
    private static int StartYear(string academicYear) => int.Parse(academicYear.AsSpan(0, 4));
}
