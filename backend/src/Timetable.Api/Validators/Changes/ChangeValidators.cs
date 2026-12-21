using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Contracts.Changes;
using Timetable.Api.Data;
using Timetable.Api.Domain.Common;

namespace Timetable.Api.Validators.Changes;

// The timing rules (teaching hours, lunch, lecture length) need the class being changed,
// so ClassChangeService checks them.

public class CancelClassRequestValidator : AbstractValidator<CancelClassRequest>
{
    public CancelClassRequestValidator()
    {
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Give a reason; students will see it.").MaximumLength(TextLimits.Reason);
    }
}

public class RescheduleClassRequestValidator : AbstractValidator<RescheduleClassRequest>
{
    public RescheduleClassRequestValidator(ApplicationDbContext db)
    {
        RuleFor(x => x.Date).NotEmpty();
        RuleFor(x => x.EndTime).GreaterThan(x => x.StartTime).WithMessage("The class must end after it starts.");
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Give a reason; students will see it.").MaximumLength(TextLimits.Reason);
        RuleFor(x => x.HallId)
            .MustAsync((id, ct) => db.Halls.AnyAsync(h => h.Id == id, ct))
            .When(x => x.HallId is not null)
            .WithMessage("Hall does not exist.");
    }
}

public class RelocateClassRequestValidator : AbstractValidator<RelocateClassRequest>
{
    public RelocateClassRequestValidator(ApplicationDbContext db)
    {
        RuleFor(x => x.HallId).NotEmpty()
            .MustAsync((id, ct) => db.Halls.AnyAsync(h => h.Id == id, ct))
            .WithMessage("Hall does not exist.");
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Give a reason; students will see it.").MaximumLength(TextLimits.Reason);
    }
}
