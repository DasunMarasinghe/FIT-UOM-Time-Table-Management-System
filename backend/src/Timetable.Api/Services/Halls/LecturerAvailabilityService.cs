using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Contracts.Halls;
using Timetable.Api.Data;
using Timetable.Api.Domain.Halls;

namespace Timetable.Api.Services.Halls;

/// <summary>
/// When each lecturer can and cannot teach. Lecturers keep their own list (/me/availability);
/// coordinators and admins can see and edit anyone's (/lecturers/{id}/availability).
/// Saving replaces the whole weekly list, so the screen can send it as one form.
/// </summary>
public class LecturerAvailabilityService(ApplicationDbContext db)
{
    /// <summary>The lecturer record linked to a sign-in account.</summary>
    public async Task<Guid> GetLecturerIdForUserAsync(string userId, CancellationToken ct) =>
        await db.Lecturers.Where(l => l.UserId == userId).Select(l => (Guid?)l.Id).FirstOrDefaultAsync(ct)
        ?? throw new NoLecturerProfileException();

    public async Task<LecturerAvailabilityDto> GetAsync(Guid lecturerId, CancellationToken ct)
    {
        var name = await db.Lecturers.AsNoTracking().Where(l => l.Id == lecturerId)
                       .Select(l => (l.Title + " " + l.FullName).Trim()).FirstOrDefaultAsync(ct)
                   ?? throw new NotFoundException("Lecturer", lecturerId);

        var windows = await db.LecturerAvailability.AsNoTracking()
            .Where(a => a.LecturerId == lecturerId)
            .Select(a => new LecturerAvailabilityWindowDto(a.Id, a.DayOfWeek, a.StartTime, a.EndTime, a.Available, a.Reason))
            .ToListAsync(ct);

        // Monday first, Sunday last.
        var ordered = windows.OrderBy(w => ((int)w.DayOfWeek + 6) % 7).ThenBy(w => w.StartTime).ToList();
        return new LecturerAvailabilityDto(lecturerId, name, ordered);
    }

    public async Task<LecturerAvailabilityDto> ReplaceAsync(
        Guid lecturerId, LecturerAvailabilityRequest request, CancellationToken ct)
    {
        if (!await db.Lecturers.AnyAsync(l => l.Id == lecturerId, ct))
            throw new NotFoundException("Lecturer", lecturerId);

        var old = await db.LecturerAvailability.Where(a => a.LecturerId == lecturerId).ToListAsync(ct);
        db.LecturerAvailability.RemoveRange(old);

        db.LecturerAvailability.AddRange(request.Windows.Select(w => new LecturerAvailability
        {
            LecturerId = lecturerId,
            DayOfWeek = w.DayOfWeek,
            StartTime = w.StartTime,
            EndTime = w.EndTime,
            Available = w.Available,
            Reason = string.IsNullOrWhiteSpace(w.Reason) ? null : w.Reason.Trim(),
        }));

        await db.SaveChangesAsync(ct);
        return await GetAsync(lecturerId, ct);
    }
}
