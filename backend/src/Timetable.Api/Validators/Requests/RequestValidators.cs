using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Contracts.Requests;
using Timetable.Api.Data;
using Timetable.Api.Domain.Common;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Validators.Requests;

public class SubmitClassRequestValidator : AbstractValidator<SubmitClassRequest>
{
    public SubmitClassRequestValidator(ApplicationDbContext db)
    {
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.OfferingId).NotEmpty()
            .MustAsync((id, ct) => db.Offerings.AnyAsync(o => o.Id == id, ct))
            .WithMessage("Offering does not exist.");
        RuleFor(x => x.HallId).NotEmpty()
            .MustAsync((id, ct) => db.Halls.AnyAsync(h => h.Id == id, ct))
            .WithMessage("Hall does not exist.");
        RuleFor(x => x.Purpose).NotEmpty().MaximumLength(TextLimits.Reason);
        RuleFor(x => x.Participants).InclusiveBetween(1, InputLimits.MaxCount).When(x => x.Participants is not null);
        RuleFor(x => x.ReplacesOccurrenceId).NotEmpty()
            .When(x => x.Type == Domain.Requests.ClassRequestType.Makeup)
            .WithMessage("A makeup class must name the cancelled class it replaces.");

        // The timetable's own timing rules (teaching days, hours, lunch, Union Hour, lengths).
        RuleFor(x => x).Custom((r, context) =>
            AddTimingProblems(context, r.Date, r.StartTime, r.EndTime, r.GroupNumber));
    }

    internal static void AddTimingProblems<T>(
        ValidationContext<T> context, DateOnly date, TimeOnly start, TimeOnly end, int? group)
    {
        foreach (var (field, message) in Session.FindProblems(
                     date.DayOfWeek, start, end, SessionType.Lecture, Recurrence.Once, date, group))
        {
            context.AddFailure(char.ToUpperInvariant(field[0]) + field[1..], message);
        }
    }
}

public class ChangeRequestTimeValidator : AbstractValidator<ChangeRequestTime>
{
    public ChangeRequestTimeValidator(ApplicationDbContext db)
    {
        RuleFor(x => x.HallId).NotEmpty()
            .MustAsync((id, ct) => db.Halls.AnyAsync(h => h.Id == id, ct))
            .WithMessage("Hall does not exist.");
        RuleFor(x => x).Custom((r, context) =>
            SubmitClassRequestValidator.AddTimingProblems(context, r.Date, r.StartTime, r.EndTime, null));
    }
}

public class RejectRequestValidator : AbstractValidator<RejectRequest>
{
    public RejectRequestValidator()
    {
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Give a reason, so the requester knows what to change.")
            .MaximumLength(TextLimits.Reason);
    }
}

public class ApproveRequestValidator : AbstractValidator<ApproveRequest>
{
    public ApproveRequestValidator()
    {
        RuleFor(x => x.Comment).MaximumLength(TextLimits.Reason);
    }
}
