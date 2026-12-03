using Microsoft.EntityFrameworkCore;
using Timetable.Api.Data;

namespace Timetable.Api.Services.Timetable;

/// <summary>Rules shared by the timetable services, checked before anything is planned or saved.</summary>
public static class TimetableGuards
{
    /// <summary>
    /// A lecturer can only teach an offering they are allocated to, as MAIN or ASSISTANT
    /// (Member 4's allocations). Otherwise 400 LECTURER_NOT_ALLOCATED.
    /// </summary>
    public static async Task EnsureAllocatedAsync(
        ApplicationDbContext db, Guid offeringId, Guid lecturerId, CancellationToken ct)
    {
        if (await db.Allocations.AnyAsync(a => a.OfferingId == offeringId && a.LecturerId == lecturerId, ct))
        {
            return;
        }

        var lecturer = await db.Lecturers.AsNoTracking()
            .Where(l => l.Id == lecturerId)
            .Select(l => (l.Title + " " + l.FullName).Trim())
            .FirstOrDefaultAsync(ct) ?? "This lecturer";

        var offering = await db.Offerings.AsNoTracking()
            .Where(o => o.Id == offeringId)
            .Select(o => o.Subject.Code + " for " + o.Batch.Name)
            .FirstOrDefaultAsync(ct) ?? "this offering";

        throw new TimetableException(StatusCodes.Status400BadRequest, "LECTURER_NOT_ALLOCATED",
            "Lecturer not allocated",
            $"{lecturer} is not allocated to {offering}. Allocate them first.");
    }
}
