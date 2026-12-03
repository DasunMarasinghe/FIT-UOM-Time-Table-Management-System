using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.Paging;
using Timetable.Api.Data;
using Timetable.Api.Models;

namespace Timetable.Api.Controllers;

/// <summary>
/// Users &amp; Access (Member 1): the admin lists accounts and creates new ones, e.g. students.
/// Passwords are hashed by ASP.NET Identity; they are never stored or returned as text.
/// </summary>
[ApiController]
[Authorize(Roles = Roles.Admin)]
[Route("api/v1/users")]
[Produces("application/json")]
public sealed class UsersController(
    ApplicationDbContext db,
    UserManager<ApplicationUser> userManager) : ControllerBase
{
    [HttpGet]
    public async Task<PagedResult<UserListItemDto>> List([FromQuery] UserQuery query, CancellationToken ct)
    {
        var users = db.Users.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Role))
        {
            var role = query.Role;
            users = users.Where(u => db.UserRoles.Any(ur =>
                ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == role)));
        }

        if (query.Search is { Length: > 0 } search)
        {
            var upper = search.Trim().ToUpperInvariant();
            users = users.Where(u =>
                u.NormalizedEmail!.Contains(upper) || u.FullName.ToUpper().Contains(upper));
        }

        var total = await users.CountAsync(ct);

        var page = await users
            .OrderBy(u => u.FullName).ThenBy(u => u.Email)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(u => new
            {
                u.Id,
                u.Email,
                u.FullName,
                u.BatchId,
                BatchName = db.Batches.Where(b => b.Id == u.BatchId).Select(b => b.Name).FirstOrDefault(),
                Roles = db.UserRoles.Where(ur => ur.UserId == u.Id)
                    .Join(db.Roles, ur => ur.RoleId, r => r.Id, (_, r) => r.Name!)
                    .ToList(),
            })
            .ToListAsync(ct);

        var items = page
            .Select(u => new UserListItemDto(
                u.Id, u.Email ?? string.Empty, u.FullName, u.Roles.Order().ToList(), u.BatchId, u.BatchName))
            .ToList();

        return new PagedResult<UserListItemDto>(items, query.Page, query.PageSize, total);
    }

    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UserListItemDto>> Create(CreateUserRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim();

        if (await userManager.FindByEmailAsync(email) is not null)
        {
            throw new ConflictException("DUPLICATE", "Email already used",
                $"An account with the email {email} already exists.");
        }

        var batchId = request.Role == Roles.Student ? request.BatchId : null;

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = request.FullName.Trim(),
            BatchId = batchId,
        };

        var created = await userManager.CreateAsync(user, request.Password);
        if (!created.Succeeded)
        {
            // Mostly password rules, e.g. "Passwords must have at least one digit".
            return IdentityProblem(created);
        }

        var addedRole = await userManager.AddToRoleAsync(user, request.Role);
        if (!addedRole.Succeeded)
        {
            await userManager.DeleteAsync(user);
            return IdentityProblem(addedRole);
        }

        var batchName = batchId is null
            ? null
            : await db.Batches.Where(b => b.Id == batchId).Select(b => b.Name).FirstOrDefaultAsync(ct);

        return StatusCode(StatusCodes.Status201Created,
            new UserListItemDto(user.Id, email, user.FullName, [request.Role], batchId, batchName));
    }

    /// <summary>400 in the same shape as FluentValidationFilter, with the password errors under "password".</summary>
    private BadRequestObjectResult IdentityProblem(IdentityResult result)
    {
        var errors = new Dictionary<string, string[]>
        {
            ["password"] = result.Errors.Select(e => e.Description).ToArray(),
        };
        var problem = new ValidationProblemDetails(errors)
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "Validation failed",
            Instance = HttpContext.Request.Path,
        };
        problem.Extensions["code"] = "VALIDATION";
        return BadRequest(problem);
    }
}

public sealed record UserListItemDto(
    string Id,
    string Email,
    string FullName,
    IReadOnlyList<string> Roles,
    Guid? BatchId,
    string? BatchName);

public sealed class UserQuery : PageQuery
{
    /// <summary>Only users with this role, e.g. "Student".</summary>
    public string? Role { get; set; }
}

/// <param name="BatchId">Required for students; ignored for other roles.</param>
public sealed record CreateUserRequest(
    string Email,
    string FullName,
    string Password,
    string Role,
    Guid? BatchId = null);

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
