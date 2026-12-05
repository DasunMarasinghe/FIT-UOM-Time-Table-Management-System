using FluentValidation;
using Timetable.Api.Contracts.Student;
using Timetable.Api.Validators.Timetable;

namespace Timetable.Api.Validators.Student;

public sealed class StudentTimetableQueryValidator : AbstractValidator<StudentTimetableQuery>
{
    public StudentTimetableQueryValidator()
    {
        RuleFor(x => x.From).NotEmpty();
        RuleFor(x => x.To).NotEmpty()
            .GreaterThanOrEqualTo(x => x.From).WithMessage("'To' cannot be before 'From'.")
            .Must((q, to) => to.DayNumber - q.From.DayNumber < OccurrenceQueryValidator.MaxDays)
            .WithMessage($"Ask for at most {OccurrenceQueryValidator.MaxDays} days at a time.");
    }
}
