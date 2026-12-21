using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Contracts.Academic;
using Timetable.Api.Data;
using Timetable.Api.Domain.Common;

namespace Timetable.Api.Validators.Academic;

// One validator per request. These are reused by the CSV import later, so keep the rules here, not in controllers.
// Uniqueness (duplicate codes) is enforced by the database and returned as 409 DUPLICATE.

public static class AcademicRules
{
    public const string SubjectCodePattern = "^[A-Z]{2}[0-9]{4}$";
    public const string AcademicYearPattern = "^[0-9]{4}/[0-9]{4}$";

    public static int MaxIntakeYear => DateTime.UtcNow.Year + 1;
}

public class DepartmentRequestValidator : AbstractValidator<DepartmentRequest>
{
    public DepartmentRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().Matches("^[A-Z]{2,10}$")
            .WithMessage("Department code must be 2 to 10 capital letters, e.g. IT.");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
    }
}

public class DegreeProgrammeRequestValidator : AbstractValidator<DegreeProgrammeRequest>
{
    public DegreeProgrammeRequestValidator(ApplicationDbContext db)
    {
        RuleFor(x => x.Code).NotEmpty().Matches("^[A-Z0-9-]{2,20}$")
            .WithMessage("Programme code must be 2 to 20 capital letters, digits or dashes.");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.DepartmentId).NotEmpty()
            .MustAsync((id, ct) => db.Departments.AnyAsync(d => d.Id == id, ct))
            .WithMessage("Department does not exist.");
    }
}

public class BatchRequestValidator : AbstractValidator<BatchRequest>
{
    public BatchRequestValidator(ApplicationDbContext db)
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.IntakeYear).InclusiveBetween(2000, AcademicRules.MaxIntakeYear)
            .WithMessage(x => $"Intake year must be between 2000 and {AcademicRules.MaxIntakeYear}.");
        RuleFor(x => x.Size).InclusiveBetween(1, InputLimits.MaxCount);
        RuleFor(x => x.DegreeProgrammeId).NotEmpty()
            .MustAsync((id, ct) => db.DegreeProgrammes.AnyAsync(p => p.Id == id, ct))
            .WithMessage("Degree programme does not exist.");
    }
}

public class SubjectRequestValidator : AbstractValidator<SubjectRequest>
{
    public SubjectRequestValidator(ApplicationDbContext db)
    {
        RuleFor(x => x.Code).NotEmpty().Matches(AcademicRules.SubjectCodePattern)
            .WithMessage("Subject code must be two capital letters and four digits, e.g. IN2101.");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Credits).GreaterThan(0).LessThanOrEqualTo(20);
        RuleFor(x => x.WeeklyHours).InclusiveBetween(1, InputLimits.MaxWeeklyHours);
        RuleFor(x => x.DepartmentId).NotEmpty()
            .MustAsync((id, ct) => db.Departments.AnyAsync(d => d.Id == id, ct))
            .WithMessage("Department does not exist.");
    }
}

public class SemesterRequestValidator : AbstractValidator<SemesterRequest>
{
    public SemesterRequestValidator()
    {
        RuleFor(x => x.AcademicYear).NotEmpty().Matches(AcademicRules.AcademicYearPattern)
            .WithMessage("Academic year must look like 2026/2027.")
            .Must(BeConsecutiveYears).WithMessage("Academic year must be two consecutive years, e.g. 2026/2027.");
        RuleFor(x => x.Number).InclusiveBetween(1, 3);
        RuleFor(x => x.EndDate).GreaterThan(x => x.StartDate).WithMessage("End date must be after the start date.");
        RuleFor(x => x.WeekPattern).IsInEnum();
        RuleFor(x => x.Status).IsInEnum();
    }

    private static bool BeConsecutiveYears(string value)
    {
        var parts = value?.Split('/');
        return parts is { Length: 2 }
               && int.TryParse(parts[0], out var first)
               && int.TryParse(parts[1], out var second)
               && second == first + 1;
    }
}

public class CalendarEventRequestValidator : AbstractValidator<CalendarEventRequest>
{
    public CalendarEventRequestValidator(ApplicationDbContext db)
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.EndsOn).GreaterThanOrEqualTo(x => x.StartsOn).WithMessage("End date cannot be before the start date.");
        RuleFor(x => x.SemesterId).NotEmpty();

        RuleFor(x => x)
            .CustomAsync(async (request, context, ct) =>
            {
                if (request.SemesterId == Guid.Empty) return;
                var semester = await db.Semesters.AsNoTracking()
                    .Where(s => s.Id == request.SemesterId)
                    .Select(s => new { s.StartDate, s.EndDate })
                    .FirstOrDefaultAsync(ct);

                if (semester is null)
                    context.AddFailure(nameof(request.SemesterId), "Semester does not exist.");
                else if (request.StartsOn < semester.StartDate || request.EndsOn > semester.EndDate)
                    context.AddFailure(nameof(request.StartsOn),
                        $"Event must fall inside the semester ({semester.StartDate:yyyy-MM-dd} to {semester.EndDate:yyyy-MM-dd}).");
            });
    }
}

public class LecturerRequestValidator : AbstractValidator<LecturerRequest>
{
    public LecturerRequestValidator(ApplicationDbContext db)
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Email).EmailAddress().MaximumLength(256).When(x => !string.IsNullOrEmpty(x.Email));
        RuleFor(x => x.Title).NotEmpty().MaximumLength(20);
        RuleFor(x => x.MaxWeeklyHours).InclusiveBetween(1, InputLimits.MaxWeeklyHours);
        RuleFor(x => x.DepartmentId).NotEmpty()
            .MustAsync((id, ct) => db.Departments.AnyAsync(d => d.Id == id, ct))
            .WithMessage("Department does not exist.");
        RuleFor(x => x.UserId!)
            .MustAsync((id, ct) => db.Users.AnyAsync(u => u.Id == id, ct))
            .WithMessage("User account does not exist.")
            .When(x => !string.IsNullOrEmpty(x.UserId));
    }
}

public class OfferingRequestValidator : AbstractValidator<OfferingRequest>
{
    public OfferingRequestValidator(ApplicationDbContext db)
    {
        RuleFor(x => x.ExpectedStudents).InclusiveBetween(1, InputLimits.MaxCount);
        RuleFor(x => x.SemesterId).NotEmpty()
            .MustAsync((id, ct) => db.Semesters.AnyAsync(s => s.Id == id, ct))
            .WithMessage("Semester does not exist.");
        RuleFor(x => x.SubjectId).NotEmpty()
            .MustAsync((id, ct) => db.Subjects.AnyAsync(s => s.Id == id, ct))
            .WithMessage("Subject does not exist.");
        RuleFor(x => x.BatchId).NotEmpty()
            .MustAsync((id, ct) => db.Batches.AnyAsync(b => b.Id == id, ct))
            .WithMessage("Batch does not exist.");
    }
}
