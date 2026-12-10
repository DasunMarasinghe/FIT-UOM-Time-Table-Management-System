using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Contracts.Halls;
using Timetable.Api.Contracts.Reports;
using Timetable.Api.Data;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Changes;
using Timetable.Api.Services.Academic;
using Timetable.Api.Services.Halls;
using Timetable.Api.Services.Timetable;
using Timetable.Application.Academic;
using Timetable.Application.Halls;
using Timetable.Application.Reports;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Services.Reports;

/// <summary>
/// Hall utilisation, change and workload reports (Member 5; screens 07 and 39). Workload numbers
/// come from Member 4's engine, so the report and the workload screen always agree.
/// </summary>
public sealed class ReportService(ApplicationDbContext db, AcademicCalendar calendar, WorkloadService workload)
{
    /// <summary>The rows of the peak-hour grid on screen 39.</summary>
    private static readonly DayBlock[] PeakBands =
    [
        new(new(8, 0), new(10, 0)),
        new(new(10, 0), new(12, 0)),
        new(new(13, 0), new(15, 0)),
        new(new(15, 0), new(17, 0)),
    ];

    public async Task<UtilisationReportDto> UtilisationAsync(ReportQuery query, CancellationToken ct)
    {
        var period = await PeriodAsync(query, ct);

        var halls = await db.Halls.AsNoTracking()
            .OrderBy(h => h.Name)
            .Select(h => new { h.Id, h.Name, BuildingName = h.Building.Name })
            .ToListAsync(ct);

        var windows = (await db.HallAvailability.AsNoTracking()
                .Select(a => new
                {
                    a.HallId,
                    Window = new AvailabilityWindow(
                        a.DayOfWeek, a.StartTime, a.EndTime, a.Available, a.EffectiveFrom, a.EffectiveTo),
                })
                .ToListAsync(ct))
            .ToLookup(a => a.HallId, a => a.Window);

        var rangeStart = SriLankaTime.ToUtc(period.From, TimeOnly.MinValue);
        var rangeEnd = SriLankaTime.ToUtc(period.To.AddDays(1), TimeOnly.MinValue);
        var maintenance = (await db.HallMaintenance.AsNoTracking()
                .Where(m => m.StartsAt < rangeEnd && m.EndsAt > rangeStart)
                .Select(m => new { m.HallId, Period = new MaintenancePeriod(m.StartsAt, m.EndsAt, m.Reason) })
                .ToListAsync(ct))
            .ToLookup(m => m.HallId, m => m.Period);

        var classes = TimetableQueries.LiveOccurrences(db)
            .Where(o => o.Session.Offering.SemesterId == period.SemesterId
                        && o.Status != OccurrenceStatus.Cancelled
                        && o.Date >= period.From && o.Date <= period.To);
        if (query.DepartmentId is { } department)
        {
            classes = classes.Where(o => o.Session.Offering.Subject.DepartmentId == department);
        }

        var booked = (await classes.Select(o => new { o.HallId, o.Date, o.StartsAt, o.EndsAt }).ToListAsync(ct))
            .ToLookup(o => (o.HallId, o.Date), o => new DayBlock(
                TimeOnly.FromDateTime(SriLankaTime.ToLocal(o.StartsAt)),
                TimeOnly.FromDateTime(SriLankaTime.ToLocal(o.EndsAt))));

        // Holidays and exam weeks are not open time: nothing can be timetabled on them.
        var semester = await calendar.LoadAsync(period.SemesterId, ct);
        var dates = Enumerable.Range(0, period.To.DayNumber - period.From.DayNumber + 1)
            .Select(period.From.AddDays)
            .Where(d => TeachingDayRules.IsTeachingDay(d.DayOfWeek)
                        && TeachingCalendar.IsTeachingDay(d, semester.Start, semester.End, semester.Periods))
            .ToList();

        var peak = TeachingDayRules.TeachingDays
            .SelectMany(day => PeakBands.Select(band => (day, band)))
            .ToDictionary(cell => cell, _ => (Open: TimeSpan.Zero, Booked: TimeSpan.Zero));

        var rows = new List<HallUsageDto>();
        var allOpen = TimeSpan.Zero;
        var allBooked = TimeSpan.Zero;
        foreach (var hall in halls)
        {
            var hallWindows = windows[hall.Id].ToList();
            var hallMaintenance = maintenance[hall.Id].ToList();
            var days = dates.Select(date =>
            {
                var open = HallUsage.OpenBlocks(date, hallWindows, hallMaintenance);
                // Only booked time inside open time counts, so a hall is never more than 100% used.
                var used = HallUsage.Intersect(open, HallUsage.Merge(booked[(hall.Id, date)]));

                foreach (var band in PeakBands)
                {
                    var key = (date.DayOfWeek, band);
                    var cell = peak[key];
                    peak[key] = (
                        cell.Open + HallUsage.Length(HallUsage.Intersect(open, [band])),
                        cell.Booked + HallUsage.Length(HallUsage.Intersect(used, [band])));
                }

                return (Date: date, Open: HallUsage.Length(open), Booked: HallUsage.Length(used));
            }).ToList();

            var weeks = days.GroupBy(d => SriLankaTime.WeekStart(d.Date))
                .Select(g =>
                {
                    var open = Sum(g.Select(d => d.Open));
                    var used = Sum(g.Select(d => d.Booked));
                    return new WeekUsageDto(g.Key, Hours(open), Hours(used), HallUsage.Percent(used, open));
                })
                .ToList();

            var peakDay = days.Where(d => d.Booked > TimeSpan.Zero)
                .GroupBy(d => d.Date.DayOfWeek)
                .OrderByDescending(g => Sum(g.Select(d => d.Booked))).ThenBy(g => g.Key)
                .Select(g => (DayOfWeek?)g.Key)
                .FirstOrDefault();

            var hallOpen = Sum(days.Select(d => d.Open));
            var hallBooked = Sum(days.Select(d => d.Booked));
            allOpen += hallOpen;
            allBooked += hallBooked;
            rows.Add(new HallUsageDto(
                hall.Id, hall.Name, hall.BuildingName,
                Hours(hallOpen), Hours(hallBooked), HallUsage.Percent(hallBooked, hallOpen), weeks, peakDay));
        }

        return new UtilisationReportDto(
            period, Hours(allOpen), Hours(allBooked), HallUsage.Percent(allBooked, allOpen),
            rows.OrderByDescending(r => r.UsedPercent ?? -1).ThenBy(r => r.HallName).ToList(),
            peak.OrderBy(p => p.Key.day).ThenBy(p => p.Key.band.Start)
                .Select(p => new PeakHourDto(
                    p.Key.day, p.Key.band.Start, p.Key.band.End, HallUsage.Percent(p.Value.Booked, p.Value.Open)))
                .ToList());
    }

    public async Task<ChangeReportDto> ChangesAsync(ReportQuery query, CancellationToken ct)
    {
        var period = await PeriodAsync(query, ct);

        // History stays in the report even when the class or session was later deleted.
        var changes = db.SessionChanges.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.DeletedAt == null
                        && c.Occurrence.Session.Offering.SemesterId == period.SemesterId
                        && c.PreviousDate >= period.From && c.PreviousDate <= period.To);
        if (query.DepartmentId is { } department)
        {
            changes = changes.Where(c => c.Occurrence.Session.Offering.Subject.DepartmentId == department);
        }

        var rows = await changes
            .OrderBy(c => c.PreviousDate).ThenBy(c => c.PreviousStartTime).ThenBy(c => c.Id)
            .Select(c => new
            {
                c.PreviousDate, c.PreviousStartTime, c.PreviousEndTime, PreviousHallName = c.PreviousHall.Name,
                SubjectCode = c.Occurrence.Session.Offering.Subject.Code,
                SubjectName = c.Occurrence.Session.Offering.Subject.Name,
                BatchName = c.Occurrence.Batch.Name,
                c.Occurrence.LecturerId,
                LecturerName = c.Occurrence.Lecturer.Title + " " + c.Occurrence.Lecturer.FullName,
                c.Type, c.Reason, c.NewDate, c.NewStartTime, c.NewEndTime,
                NewHallName = c.NewHall == null ? null : c.NewHall.Name,
                ChangedBy = db.Users.Where(u => u.Id == c.ChangedByUserId).Select(u => u.FullName).FirstOrDefault(),
                c.CreatedAt,
            })
            .ToListAsync(ct);

        static ChangeCountsDto Count(IEnumerable<SessionChangeType> types)
        {
            var list = types.ToList();
            return new ChangeCountsDto(
                list.Count(t => t == SessionChangeType.Cancel),
                list.Count(t => t == SessionChangeType.Reschedule),
                list.Count(t => t == SessionChangeType.Relocate));
        }

        return new ChangeReportDto(
            period,
            Count(rows.Select(r => r.Type)),
            rows.GroupBy(r => (r.SubjectCode, r.SubjectName)).OrderBy(g => g.Key.SubjectCode)
                .Select(g => new SubjectChangesDto(g.Key.SubjectCode, g.Key.SubjectName, Count(g.Select(r => r.Type))))
                .ToList(),
            rows.GroupBy(r => (r.LecturerId, r.LecturerName)).OrderBy(g => g.Key.LecturerName)
                .Select(g => new LecturerChangesDto(
                    g.Key.LecturerId, g.Key.LecturerName.Trim(), Count(g.Select(r => r.Type))))
                .ToList(),
            rows.GroupBy(r => SriLankaTime.WeekStart(r.PreviousDate)).OrderBy(g => g.Key)
                .Select(g => new WeekChangesDto(g.Key, Count(g.Select(r => r.Type))))
                .ToList(),
            rows.Select(r => new ChangeRowDto(
                    r.PreviousDate, r.PreviousStartTime, r.PreviousEndTime, r.PreviousHallName,
                    r.SubjectCode, r.BatchName, r.LecturerName.Trim(), r.Type, r.Reason,
                    r.NewDate, r.NewStartTime, r.NewEndTime, r.NewHallName,
                    r.ChangedBy ?? string.Empty, r.CreatedAt))
                .ToList());
    }

    /// <summary>Every lecturer's workload for the semester. Dates do not apply.</summary>
    public async Task<(ReportPeriodDto Period, IReadOnlyList<LecturerWorkloadDto> Lecturers)> WorkloadAsync(
        ReportQuery query, CancellationToken ct)
    {
        var period = await PeriodAsync(new ReportQuery { SemesterId = query.SemesterId }, ct);
        var departments = await workload.BalanceAsync(
            new BalanceQuery { SemesterId = period.SemesterId, DepartmentId = query.DepartmentId }, ct);

        return (period, departments
            .SelectMany(d => d.Lecturers)
            .OrderByDescending(l => l.LoadPercent).ThenBy(l => l.LecturerName)
            .ToList());
    }

    /// <summary>The semester, and the requested dates cut down to it.</summary>
    private async Task<ReportPeriodDto> PeriodAsync(ReportQuery query, CancellationToken ct)
    {
        var semesters = db.Semesters.AsNoTracking();
        semesters = query.SemesterId is { } wanted
            ? semesters.Where(s => s.Id == wanted)
            : semesters.Where(s => s.Status == SemesterStatus.Active);

        var semester = await semesters
                           .Select(s => new { s.Id, s.AcademicYear, s.Number, s.StartDate, s.EndDate })
                           .FirstOrDefaultAsync(ct)
                       ?? throw (query.SemesterId is { } missing
                           ? new NotFoundException("Semester", missing)
                           : (ApiException)new SemesterRequiredException());

        var from = query.From is { } f && f > semester.StartDate ? f : semester.StartDate;
        var to = query.To is { } t && t < semester.EndDate ? t : semester.EndDate;

        return new ReportPeriodDto(
            semester.Id, $"{semester.AcademicYear} Semester {semester.Number}", from, to < from ? from.AddDays(-1) : to);
    }

    private static TimeSpan Sum(IEnumerable<TimeSpan> times) => TimeSpan.FromTicks(times.Sum(t => t.Ticks));

    private static decimal Hours(TimeSpan time) => Math.Round((decimal)time.TotalHours, 2);
}
