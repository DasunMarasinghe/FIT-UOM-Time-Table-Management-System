using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Contracts.Timetable;
using Timetable.Api.Data;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Validators.Timetable;

public class SessionRequestValidator : AbstractValidator<SessionRequest>
{
    public SessionRequestValidator(ApplicationDbContext db)
    {
        RuleFor(x => x.OfferingId).NotEmpty()
            .MustAsync((id, ct) => db.Offerings.AnyAsync(o => o.Id == id, ct))
            .WithMessage("Offering does not exist.");
        RuleFor(x => x.LecturerId).NotEmpty()
            .MustAsync((id, ct) => db.Lecturers.AnyAsync(l => l.Id == id, ct))
            .WithMessage("Lecturer does not exist.");
        RuleFor(x => x.HallId).NotEmpty();
        RuleFor(x => x.DayOfWeek).IsInEnum();
        RuleFor(x => x.SessionType).IsInEnum();
        RuleFor(x => x.Recurrence).IsInEnum();

        // The same timing rules the domain Session enforces (teaching days, 08:15-19:30,
        // lunch, Union Hour, lecture length, one-off date, group number).
        RuleFor(x => x).Custom((request, context) =>
        {
            foreach (var (field, message) in Session.FindProblems(
                         request.DayOfWeek, request.StartTime, request.EndTime,
                         request.SessionType, request.Recurrence, request.OnceDate,
                         request.GroupNumber))
            {
                context.AddFailure(char.ToUpperInvariant(field[0]) + field[1..], message);
            }
        });
    }
}

public class OccurrenceQueryValidator : AbstractValidator<OccurrenceQuery>
{
    public const int MaxDays = 62;

    public OccurrenceQueryValidator()
    {
        RuleFor(x => x.From).NotEmpty();
        RuleFor(x => x.To).NotEmpty()
            .GreaterThanOrEqualTo(x => x.From).WithMessage("'To' cannot be before 'From'.")
            .Must((q, to) => to.DayNumber - q.From.DayNumber < MaxDays)
            .WithMessage($"Ask for at most {MaxDays} days at a time.");
    }
}
