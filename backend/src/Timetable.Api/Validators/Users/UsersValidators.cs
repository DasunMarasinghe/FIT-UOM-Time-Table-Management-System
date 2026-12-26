using System.Text.RegularExpressions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Contracts.Users;
using Timetable.Api.Data;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Validators.Users;

public sealed class CreateUserRequestValidator : AbstractValidator<CreateUserRequest>
{
    public CreateUserRequestValidator(ApplicationDbContext db)
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Password).NotEmpty();
        RuleFor(x => x.Role).MustBeARole();

        When(x => Roles.IsStudent(x.Role), () =>
        {
            RuleFor(x => x.BatchId).MustBeABatch(db);
            RuleFor(x => x.IndexNumber).MustBeAnIndexNumber();
        });

        When(x => x.Role == Roles.Lecturer && x.LecturerId is not null, () =>
        {
            RuleFor(x => x.LecturerId!.Value).Cascade(CascadeMode.Stop)
                .MustAsync((id, ct) => db.Lecturers.AnyAsync(l => l.Id == id, ct))
                .WithMessage("Lecturer does not exist.")
                .MustAsync((id, ct) => db.Lecturers.AnyAsync(l => l.Id == id && l.UserId == null, ct))
                .WithMessage("This lecturer already has an account.")
                .OverridePropertyName("LecturerId");
        });
    }
}

public sealed class UpdateUserRequestValidator : AbstractValidator<UpdateUserRequest>
{
    public UpdateUserRequestValidator(ApplicationDbContext db)
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Role).MustBeARole();

        When(x => Roles.IsStudent(x.Role), () =>
        {
            RuleFor(x => x.BatchId).MustBeABatch(db);
            RuleFor(x => x.IndexNumber).MustBeAnIndexNumber();
        });
    }
}

/// <summary>The rules that creating and editing an account share.</summary>
internal static class UserRules
{
    /// <summary>Two-digit intake year, four digits and a letter, e.g. 244122X.</summary>
    private const string IndexNumberPattern = "^[0-9]{6}[A-Za-z]$";

    public static void MustBeARole<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty()
            .Must(role => Roles.All.Contains(role))
            .WithMessage($"Role must be one of: {string.Join(", ", Roles.All)}.");

    public static void MustBeABatch<T>(this IRuleBuilderInitial<T, Guid?> rule, ApplicationDbContext db) =>
        rule.Cascade(CascadeMode.Stop).NotEmpty().WithMessage("Choose the student's batch.")
            .MustAsync((id, ct) => db.Batches.AnyAsync(b => b.Id == id, ct))
            .WithMessage("Batch does not exist.");

    public static void MustBeAnIndexNumber<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(value => string.IsNullOrWhiteSpace(value) || Regex.IsMatch(value.Trim(), IndexNumberPattern))
            .WithMessage("An index number has six digits and a letter, e.g. 244122X.");
}
