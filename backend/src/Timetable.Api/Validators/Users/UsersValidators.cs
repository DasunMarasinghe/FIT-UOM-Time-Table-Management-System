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
        RuleFor(x => x.Role).NotEmpty()
            .Must(role => Roles.All.Contains(role))
            .WithMessage($"Role must be one of: {string.Join(", ", Roles.All)}.");

        When(x => x.Role == Roles.Student, () =>
        {
            RuleFor(x => x.BatchId).Cascade(CascadeMode.Stop).NotEmpty().WithMessage("Choose the student's batch.")
                .MustAsync((id, ct) => db.Batches.AnyAsync(b => b.Id == id, ct))
                .WithMessage("Batch does not exist.");
        });
    }
}
