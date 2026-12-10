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
        RuleFor(x => x.HallId).NotEmpty()
            .MustAsync((id, ct) => db.Halls.AnyAsync(h => h.Id == id, ct))
            .WithMessage("Hall does not exist.");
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

public class FreeSlotQueryValidator : AbstractValidator<FreeSlotQuery>
{
    public FreeSlotQueryValidator(ApplicationDbContext db)
    {
        RuleFor(x => x.OfferingId).NotEmpty()
            .MustAsync((id, ct) => db.Offerings.AnyAsync(o => o.Id == id, ct))
            .WithMessage("Offering does not exist.");
        RuleFor(x => x.LecturerId).NotEmpty()
            .MustAsync((id, ct) => db.Lecturers.AnyAsync(l => l.Id == id, ct))
            .WithMessage("Lecturer does not exist.");
        RuleFor(x => x.SessionType).IsInEnum();
        RuleFor(x => x.Recurrence).IsInEnum();
        RuleFor(x => x.Minutes).InclusiveBetween(15, 240)
            .Must(m => m % 15 == 0).WithMessage("Minutes must be a multiple of 15.");
        RuleFor(x => x.Minutes).Must(m => m is 60 or 120)
            .When(x => x.SessionType == SessionType.Lecture)
            .WithMessage("A lecture must last 60 or 120 minutes.");
        RuleFor(x => x.GroupNumber).InclusiveBetween(1, Session.MaxGroupNumber)
            .When(x => x.GroupNumber is not null);
        RuleFor(x => x.Limit).InclusiveBetween(1, 50);
        RuleFor(x => x.HallId!.Value)
            .MustAsync((id, ct) => db.Halls.AnyAsync(h => h.Id == id, ct))
            .WithName("HallId").WithMessage("Hall does not exist.")
            .When(x => x.HallId is not null);
        RuleFor(x => x).Must(q => q.EarliestStart is null || q.LatestEnd is null || q.EarliestStart < q.LatestEnd)
            .OverridePropertyName("LatestEnd").WithMessage("'Latest end' must be after 'earliest start'.");
        RuleFor(x => x.Equipment)
            .Must(e => e.Count <= 20).WithMessage("Choose at most 20 pieces of equipment.")
            .MustAsync(async (ids, ct) =>
            {
                var wanted = ids.Distinct().ToList();
                return await db.Equipment.CountAsync(e => wanted.Contains(e.Id), ct) == wanted.Count;
            })
            .WithMessage("Equipment does not exist.")
            .When(x => x.Equipment.Count > 0);

        When(x => x.Recurrence == Recurrence.Once, () =>
        {
            RuleFor(x => x.From).NotNull().WithMessage("A ONCE search needs 'from' and 'to'.");
            RuleFor(x => x.To).NotNull().WithMessage("A ONCE search needs 'from' and 'to'.");
            RuleFor(x => x).Must(q => q.From is null || q.To is null || q.To >= q.From)
                .WithName("To").WithMessage("'To' cannot be before 'From'.");
            RuleFor(x => x).Must(q => q.From is null || q.To is null ||
                                      q.To.Value.DayNumber - q.From.Value.DayNumber < OccurrenceQueryValidator.MaxDays)
                .WithName("To").WithMessage($"Search at most {OccurrenceQueryValidator.MaxDays} days at a time.");
        }).Otherwise(() =>
        {
            RuleFor(x => x.From).Null().WithMessage("'from' and 'to' are only for a ONCE search.");
            RuleFor(x => x.To).Null().WithMessage("'from' and 'to' are only for a ONCE search.");
        });
    }
}

public class ProblemQueryValidator : AbstractValidator<ProblemQuery>
{
    public ProblemQueryValidator(ApplicationDbContext db)
    {
        RuleFor(x => x.SemesterId).NotEmpty()
            .MustAsync((id, ct) => db.Semesters.AnyAsync(s => s.Id == id, ct))
            .WithMessage("Semester does not exist.");
        RuleFor(x => x.Severity).IsInEnum().When(x => x.Severity is not null);
    }
}
