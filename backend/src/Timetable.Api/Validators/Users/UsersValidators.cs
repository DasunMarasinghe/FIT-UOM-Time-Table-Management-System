using System.Text.RegularExpressions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Contracts.Users;
using Timetable.Api.Data;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Validators.Users;

public sealed class CreateUserRequestValidator : AbstractValidator<CreateUserRequest>
{
    public CreateUserRequestValidator(ApplicationDbContext db, IConfiguration configuration)
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);

        // Everyone signs in with a university address. Empty allows any address.
        if (configuration["Accounts:EmailDomain"] is { Length: > 0 } domain)
        {
            RuleFor(x => x.Email)
                .Must(email => email.Trim().EndsWith($"@{domain}", StringComparison.OrdinalIgnoreCase))
                .When(x => !string.IsNullOrWhiteSpace(x.Email), ApplyConditionTo.CurrentValidator)
                .WithMessage($"Use the university email address, ending with @{domain}.");
        }

        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Password).NotEmpty();
        RuleFor(x => x.Roles).MustBeRoles();

        When(x => x.Roles?.Any(Roles.IsStudent) == true, () =>
        {
            RuleFor(x => x.BatchId).MustBeABatch(db);
            RuleFor(x => x.IndexNumber).MustBeAnIndexNumber();
        });

        When(x => x.Roles?.Contains(Roles.Lecturer) == true && x.LecturerId is not null, () =>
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
        RuleFor(x => x.Roles).MustBeRoles();

        When(x => x.Roles?.Any(Roles.IsStudent) == true, () =>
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

    /// <summary>At least one known role, and never student and staff roles together.</summary>
    public static void MustBeRoles<T>(this IRuleBuilderInitial<T, IReadOnlyList<string>> rule) =>
        rule.Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Choose at least one role.")
            .Must(roles => roles.All(role => Roles.All.Contains(role)))
            .WithMessage($"Each role must be one of: {string.Join(", ", Roles.All)}.")
            .Must(roles => roles.All(Roles.IsStudent) || !roles.Any(Roles.IsStudent))
            .WithMessage("A student account cannot have staff roles. Use a separate account for staff work.");

    public static void MustBeABatch<T>(this IRuleBuilderInitial<T, Guid?> rule, ApplicationDbContext db) =>
        rule.Cascade(CascadeMode.Stop).NotEmpty().WithMessage("Choose the student's batch.")
            .MustAsync((id, ct) => db.Batches.AnyAsync(b => b.Id == id, ct))
            .WithMessage("Batch does not exist.");

    public static void MustBeAnIndexNumber<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(value => string.IsNullOrWhiteSpace(value) || Regex.IsMatch(value.Trim(), IndexNumberPattern))
            .WithMessage("An index number has six digits and a letter, e.g. 244122X.");
}
