using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Contracts.Halls;
using Timetable.Api.Data;
using Timetable.Application.Halls;
using Timetable.Application.Halls.Recommendations;

namespace Timetable.Api.Services.Halls;

/// <summary>
/// Loads what <see cref="LecturerRecommender"/> needs to suggest lecturers for an offering.
/// Every lecturer not already allocated to the offering is a candidate.
/// </summary>
public sealed class LecturerSuggestionService(ApplicationDbContext db)
{
    public async Task<IReadOnlyList<LecturerSuggestionDto>> GetAsync(Guid offeringId, CancellationToken ct)
    {
        var offering = await db.Offerings.AsNoTracking()
                           .Where(o => o.Id == offeringId)
                           .Select(o => new
                           {
                               o.SemesterId, o.SubjectId, o.Semester.StartDate,
                               o.Subject.Code, o.Subject.DepartmentId, o.Subject.WeeklyHours
                           })
                           .FirstOrDefaultAsync(ct)
                       ?? throw new NotFoundException("Offering", offeringId);

        var lecturers = await db.Lecturers.AsNoTracking()
            .Where(l => !db.Allocations.Any(a => a.OfferingId == offeringId && a.LecturerId == l.Id))
            .Select(l => new
            {
                l.Id, l.Title, l.FullName, l.DepartmentId, DepartmentCode = l.Department.Code, l.MaxWeeklyHours
            })
            .ToListAsync(ct);

        // Past teaching is read from allocations and from the timetable, as either may be all there is.
        var allocated = await db.Allocations.AsNoTracking()
            .Where(a => a.Offering.SubjectId == offering.SubjectId &&
                        a.Offering.Semester.StartDate < offering.StartDate)
            .Select(a => new { a.LecturerId, a.Offering.SemesterId })
            .ToListAsync(ct);
        var timetabled = await db.Sessions.AsNoTracking()
            .Where(s => s.Offering.SubjectId == offering.SubjectId &&
                        s.Offering.Semester.StartDate < offering.StartDate)
            .Select(s => new { s.LecturerId, s.Offering.SemesterId })
            .ToListAsync(ct);
        var pastSemesters = allocated.Concat(timetabled)
            .Distinct()
            .GroupBy(x => x.LecturerId)
            .ToDictionary(g => g.Key, g => g.Count());

        var currentHours = await db.Allocations.AsNoTracking()
            .Where(a => a.Offering.SemesterId == offering.SemesterId)
            .GroupBy(a => a.LecturerId)
            .Select(g => new { LecturerId = g.Key, Hours = g.Sum(a => a.WeeklyHours) })
            .ToDictionaryAsync(x => x.LecturerId, x => x.Hours, ct);

        var availability = (await db.LecturerAvailability.AsNoTracking().ToListAsync(ct))
            .ToLookup(a => a.LecturerId);

        var candidates = lecturers.Select(l => new LecturerCandidate(
            l.Id,
            (l.Title + " " + l.FullName).Trim(),
            l.DepartmentId,
            l.DepartmentCode,
            pastSemesters.GetValueOrDefault(l.Id),
            currentHours.GetValueOrDefault(l.Id),
            l.MaxWeeklyHours,
            availability[l.Id]
                .Select(a => new AvailabilityWindow(a.DayOfWeek, a.StartTime, a.EndTime, a.Available))
                .ToList()));

        var subject = new SubjectToTeach(offering.Code, offering.DepartmentId, offering.WeeklyHours);

        return LecturerRecommender.Rank(subject, candidates)
            .Select(s => new LecturerSuggestionDto(
                s.Lecturer.LecturerId, s.Lecturer.Name, s.Lecturer.DepartmentCode, s.Score,
                s.DepartmentPoints, s.ExperiencePoints, s.AvailabilityPoints, s.CapacityPoints,
                s.Lecturer.PastSemesters, s.Lecturer.CurrentWeeklyHours, s.Lecturer.MaxWeeklyHours,
                s.FreeWeeklyHours, s.OverLimit, s.Reason, s.Warning))
            .ToList();
    }
}
