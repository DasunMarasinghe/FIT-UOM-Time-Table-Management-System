using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Contracts.Halls;
using Timetable.Api.Data;
using Timetable.Api.Domain.Common;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Validators.Halls;

// Member 4: one validator per request. Duplicate names and allocations are enforced by the
// database and returned as 409 DUPLICATE; overlapping windows and maintenance are checked
// in the services and returned as 409 OVERLAP.

public class BuildingRequestValidator : AbstractValidator<BuildingRequest>
{
    public BuildingRequestValidator(ApplicationDbContext db)
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Location).MaximumLength(200);
        RuleFor(x => x.ManagerId)
            .MustAsync((id, ct) => db.UserRoles.AnyAsync(
                ur => ur.UserId == id && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == Roles.HallManager), ct))
            .When(x => !string.IsNullOrWhiteSpace(x.ManagerId))
            .WithMessage("The manager must be an existing user with the HallManager role.");
    }
}

public class HallRequestValidator : AbstractValidator<HallRequest>
{
    public HallRequestValidator(ApplicationDbContext db)
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Capacity).InclusiveBetween(1, InputLimits.MaxCount);
        RuleFor(x => x.HallType).IsInEnum();
        RuleFor(x => x.BuildingId).NotEmpty()
            .MustAsync((id, ct) => db.Buildings.AnyAsync(b => b.Id == id, ct))
            .WithMessage("Building does not exist.");
    }
}

public class EquipmentRequestValidator : AbstractValidator<EquipmentRequest>
{
    public EquipmentRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
    }
}

public class HallEquipmentRequestValidator : AbstractValidator<HallEquipmentRequest>
{
    public HallEquipmentRequestValidator(ApplicationDbContext db)
    {
        RuleFor(x => x.Quantity).InclusiveBetween(1, InputLimits.MaxCount);
        RuleFor(x => x.Condition).IsInEnum();
        RuleFor(x => x.EquipmentId).NotEmpty()
            .MustAsync((id, ct) => db.Equipment.AnyAsync(e => e.Id == id, ct))
            .WithMessage("Equipment does not exist.");
    }
}

public class HallAvailabilityRequestValidator : AbstractValidator<HallAvailabilityRequest>
{
    public HallAvailabilityRequestValidator()
    {
        RuleFor(x => x.DayOfWeek).IsInEnum();
        RuleFor(x => x.EndTime).GreaterThan(x => x.StartTime).WithMessage("End time must be after start time.");
        RuleFor(x => x.EffectiveTo).GreaterThanOrEqualTo(x => x.EffectiveFrom)
            .When(x => x.EffectiveFrom.HasValue && x.EffectiveTo.HasValue)
            .WithMessage("Effective to must be on or after effective from.");
    }
}

public class MaintenanceRequestValidator : AbstractValidator<MaintenanceRequest>
{
    public MaintenanceRequestValidator(ApplicationDbContext db)
    {
        RuleFor(x => x.HallId).NotEmpty()
            .MustAsync((id, ct) => db.Halls.AnyAsync(h => h.Id == id, ct))
            .WithMessage("Hall does not exist.");
        RuleFor(x => x.EndsAt).GreaterThan(x => x.StartsAt).WithMessage("Maintenance must end after it starts.");
        RuleFor(x => x).Must(x => x.EndsAt - x.StartsAt <= TimeSpan.FromDays(366))
            .WithName("EndsAt").WithMessage("Maintenance cannot last longer than a year.");
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(TextLimits.Reason);
    }
}

public class LecturerAvailabilityItemValidator : AbstractValidator<LecturerAvailabilityItem>
{
    public LecturerAvailabilityItemValidator()
    {
        RuleFor(x => x.DayOfWeek).IsInEnum();
        RuleFor(x => x.EndTime).GreaterThan(x => x.StartTime).WithMessage("End time must be after start time.");
        RuleFor(x => x.Reason).MaximumLength(TextLimits.Note);
    }
}

public class LecturerAvailabilityRequestValidator : AbstractValidator<LecturerAvailabilityRequest>
{
    public LecturerAvailabilityRequestValidator()
    {
        RuleFor(x => x.Windows).NotNull();
        RuleFor(x => x.Windows.Count).LessThanOrEqualTo(50).When(x => x.Windows is not null)
            .WithName("Windows").WithMessage("At most 50 windows.");
        RuleForEach(x => x.Windows).SetValidator(new LecturerAvailabilityItemValidator());
        RuleFor(x => x.Windows)
            .Must(windows => !HasOverlap(windows))
            .When(x => x.Windows is not null)
            .WithMessage("Two windows on the same day overlap.");
    }

    /// <summary>Windows touching end to start (08:00–10:00 and 10:00–12:00) do not overlap.</summary>
    private static bool HasOverlap(IReadOnlyList<LecturerAvailabilityItem> windows) =>
        windows.Where(w => w.EndTime > w.StartTime)
            .GroupBy(w => w.DayOfWeek)
            .Any(day => day.OrderBy(w => w.StartTime)
                .Zip(day.OrderBy(w => w.StartTime).Skip(1))
                .Any(pair => pair.Second.StartTime < pair.First.EndTime));
}

public class AllocationRequestValidator : AbstractValidator<AllocationRequest>
{
    public AllocationRequestValidator(ApplicationDbContext db)
    {
        RuleFor(x => x.WeeklyHours).InclusiveBetween(1, InputLimits.MaxWeeklyHours);
        RuleFor(x => x.Role).IsInEnum();
        RuleFor(x => x.OfferingId).NotEmpty()
            .MustAsync((id, ct) => db.Offerings.AnyAsync(o => o.Id == id, ct))
            .WithMessage("Offering does not exist.");
        RuleFor(x => x.LecturerId).NotEmpty()
            .MustAsync((id, ct) => db.Lecturers.AnyAsync(l => l.Id == id, ct))
            .WithMessage("Lecturer does not exist.");
    }
}

public class HallSuggestionQueryValidator : AbstractValidator<HallSuggestionQuery>
{
    public HallSuggestionQueryValidator(ApplicationDbContext db)
    {
        RuleFor(x => x.Date).NotNull().WithMessage("Date is required, e.g. date=2027-01-11.");
        RuleFor(x => x.Start).NotNull().WithMessage("Start is required, e.g. start=08:15.");
        RuleFor(x => x.End).NotNull().WithMessage("End is required, e.g. end=10:15.");
        RuleFor(x => x.End).GreaterThan(x => x.Start)
            .When(x => x.Start.HasValue && x.End.HasValue)
            .WithMessage("End time must be after start time.");
        RuleFor(x => x.BatchId).NotNull().When(x => x.Students is null)
            .WithMessage("Give a batch or a number of students.");
        RuleFor(x => x.BatchId!.Value)
            .MustAsync((id, ct) => db.Batches.AnyAsync(b => b.Id == id, ct))
            .WithName("BatchId").WithMessage("Batch does not exist.")
            .When(x => x.BatchId is not null);
        RuleFor(x => x.Students).InclusiveBetween(1, InputLimits.MaxCount).When(x => x.Students is not null);
        RuleFor(x => x.SessionType).IsInEnum();
        RuleFor(x => x.Equipment)
            .MustAsync(async (ids, ct) =>
                await db.Equipment.CountAsync(e => ids.Contains(e.Id), ct) == ids.Distinct().Count())
            .WithMessage("Some of the equipment does not exist.")
            .When(x => x.Equipment.Count > 0);
    }
}
