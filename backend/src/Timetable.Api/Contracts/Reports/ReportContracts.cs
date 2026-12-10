using FluentValidation;
using Timetable.Api.Domain.Changes;

namespace Timetable.Api.Contracts.Reports;

public class ReportQuery
{
    /// <summary>Defaults to the ACTIVE semester.</summary>
    public Guid? SemesterId { get; set; }

    /// <summary>Defaults to the semester's first day.</summary>
    public DateOnly? From { get; set; }

    /// <summary>Defaults to the semester's last day.</summary>
    public DateOnly? To { get; set; }

    /// <summary>The subjects' department (workload: the lecturers').</summary>
    public Guid? DepartmentId { get; set; }

    /// <summary>json (default), csv or pdf.</summary>
    public string? Format { get; set; }
}

public class ReportQueryValidator : AbstractValidator<ReportQuery>
{
    public static readonly string[] Formats = ["json", "csv", "pdf"];

    public ReportQueryValidator()
    {
        RuleFor(q => q.Format)
            .Must(f => f is null || Formats.Contains(f.ToLowerInvariant()))
            .WithMessage("Format must be json, csv or pdf.");
        RuleFor(q => q.To)
            .GreaterThanOrEqualTo(q => q.From)
            .When(q => q.From is not null && q.To is not null)
            .WithMessage("To must not be before From.");
    }
}

public record ReportPeriodDto(Guid SemesterId, string SemesterName, DateOnly From, DateOnly To);

// ---------- Hall utilisation ----------

/// <param name="UsedPercent">Null when the hall was never open in the period.</param>
public record WeekUsageDto(DateOnly WeekStart, decimal OpenHours, decimal BookedHours, int? UsedPercent);

/// <param name="PeakDay">The weekday with the most booked hours; null when nothing is booked.</param>
public record HallUsageDto(
    Guid HallId, string HallName, string BuildingName,
    decimal OpenHours, decimal BookedHours, int? UsedPercent, IReadOnlyList<WeekUsageDto> Weeks,
    DayOfWeek? PeakDay);

/// <summary>One cell of the peak-hour grid: the share of open hall time in use.</summary>
public record PeakHourDto(DayOfWeek Day, TimeOnly From, TimeOnly To, int? UsedPercent);

public record UtilisationReportDto(
    ReportPeriodDto Period,
    decimal OpenHours,
    decimal BookedHours,
    int? UsedPercent,
    IReadOnlyList<HallUsageDto> Halls,
    IReadOnlyList<PeakHourDto> PeakHours);

// ---------- Changes ----------

public record ChangeCountsDto(int Cancellations, int Reschedules, int Relocations);

public record SubjectChangesDto(string SubjectCode, string SubjectName, ChangeCountsDto Counts);

public record LecturerChangesDto(Guid LecturerId, string LecturerName, ChangeCountsDto Counts);

public record WeekChangesDto(DateOnly WeekStart, ChangeCountsDto Counts);

/// <param name="Date">The date the class had before this change.</param>
public record ChangeRowDto(
    DateOnly Date, TimeOnly StartTime, TimeOnly EndTime, string HallName,
    string SubjectCode, string BatchName, string LecturerName,
    SessionChangeType Type, string Reason,
    DateOnly? NewDate, TimeOnly? NewStartTime, TimeOnly? NewEndTime, string? NewHallName,
    string ChangedBy, DateTimeOffset ChangedAt);

public record ChangeReportDto(
    ReportPeriodDto Period,
    ChangeCountsDto Totals,
    IReadOnlyList<SubjectChangesDto> BySubject,
    IReadOnlyList<LecturerChangesDto> ByLecturer,
    IReadOnlyList<WeekChangesDto> ByWeek,
    IReadOnlyList<ChangeRowDto> Changes);
