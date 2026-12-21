using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Contracts.Exams;
using Timetable.Api.Data;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Validators.Exams;

/// <summary>Rules shared by the exam requests.</summary>
internal static class ExamRules
{
    public static readonly int[] Lengths = [60, 90, 120];

    /// <summary>The longest search, so a search stays quick: ten weeks.</summary>
    public const int MaxSearchDays = 70;

    public const int MaxRooms = 20;

    public static IRuleBuilderOptions<T, int> ExamLength<T>(this IRuleBuilder<T, int> rule) =>
        rule.Must(m => Lengths.Contains(m))
            .WithMessage("A CA exam lasts 60, 90 or 120 minutes.");

    public static IRuleBuilderOptions<T, int> SeatMargin<T>(this IRuleBuilder<T, int> rule) =>
        rule.InclusiveBetween(0, 50).WithMessage("The seat margin must be between 0 and 50 percent.");

    public static IRuleBuilderOptions<T, IReadOnlyList<Guid>> Rooms<T>(this IRuleBuilder<T, IReadOnlyList<Guid>> rule) =>
        rule.NotEmpty().WithMessage("Choose at least one room.")
            .Must(ids => ids.Count <= MaxRooms).WithMessage($"An exam can use at most {MaxRooms} rooms.")
            .Must(ids => ids.All(id => id != Guid.Empty) && ids.Distinct().Count() == ids.Count)
            .WithMessage("Each room must be given once.");

    public static void OfferingExists<T>(this IRuleBuilder<T, Guid> rule, ApplicationDbContext db) =>
        rule.NotEmpty()
            .MustAsync((id, ct) => db.Offerings.AnyAsync(o => o.Id == id, ct))
            .WithMessage("Offering does not exist.");
}

public class ExamOptionsRequestValidator : AbstractValidator<ExamOptionsRequest>
{
    public ExamOptionsRequestValidator(ApplicationDbContext db)
    {
        RuleFor(x => x.OfferingId).OfferingExists(db);
        RuleFor(x => x.DurationMinutes).ExamLength();
        RuleFor(x => x.VenueType).IsInEnum();
        RuleFor(x => x.SeatMarginPercent).SeatMargin();
        RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).WithMessage("The last date must not be before the first date.");
        RuleFor(x => x).Must(x => x.To.DayNumber - x.From.DayNumber < ExamRules.MaxSearchDays)
            .WithName("To").WithMessage($"Search at most {ExamRules.MaxSearchDays / 7} weeks at a time.");
        RuleForEach(x => x.Days).Must(TeachingDayRules.IsTeachingDay)
            .WithMessage("CA exams are held Monday to Friday.");
    }
}

public class BookExamRequestValidator : AbstractValidator<BookExamRequest>
{
    public BookExamRequestValidator(ApplicationDbContext db)
    {
        RuleFor(x => x.OfferingId).OfferingExists(db);
        RuleFor(x => x.DurationMinutes).ExamLength();
        RuleFor(x => x.VenueType).IsInEnum();
        RuleFor(x => x.SeatMarginPercent).SeatMargin();
        RuleFor(x => x.HallIds).Rooms();
    }
}

public class MoveExamRequestValidator : AbstractValidator<MoveExamRequest>
{
    public MoveExamRequestValidator()
    {
        RuleFor(x => x.HallIds).Rooms();
    }
}
