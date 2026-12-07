using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Data;
using Timetable.Api.Domain.Academic;

namespace Timetable.Api.Services.Academic;

/// <summary>Integrity rules shared by the academic services.</summary>
public static class AcademicGuards
{
    /// <summary>
    /// Closing a semester freezes it: its offerings and calendar events can no longer change
    /// (the timetable module applies the same rule to its sessions and classes).
    /// </summary>
    public static async Task EnsureSemesterOpenAsync(ApplicationDbContext db, Guid semesterId, CancellationToken ct)
    {
        var semester = await db.Semesters.AsNoTracking()
            .Where(s => s.Id == semesterId)
            .Select(s => new { s.AcademicYear, s.Number, s.Status })
            .FirstOrDefaultAsync(ct);

        if (semester?.Status == SemesterStatus.Closed)
        {
            throw SemesterClosed($"Semester {semester.AcademicYear} S{semester.Number}");
        }
    }

    public static ConflictException SemesterClosed(string label) =>
        new("SEMESTER_CLOSED", "Semester is closed", $"{label} is CLOSED, so its data can no longer change.");
}
