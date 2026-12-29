using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Users;
using Timetable.Api.Data;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Services.Auth;
using Timetable.Api.Services.Users;

namespace Timetable.Api.Controllers.Users;

/// <summary>
/// Users &amp; Access (Member 1): the admin lists, creates, edits, deactivates and deletes accounts.
/// Passwords are hashed by ASP.NET Identity; they are never stored or returned as text. With Keycloak
/// enabled the password goes to Keycloak instead, as a temporary one the user changes at first sign-in.
/// </summary>
[ApiController]
[Authorize(Roles = Roles.Admin)]
[Route("api/v1/users")]
[Produces("application/json")]
public sealed class UsersController(
    ApplicationDbContext db,
    UserManager<ApplicationUser> userManager,
    UserAccountService accounts,
    IKeycloakAdminClient keycloakAdmin,
    IOptions<KeycloakOptions> keycloakOptions) : ControllerBase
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
                u.NormalizedEmail!.Contains(upper) || u.FullName.ToUpper().Contains(upper) ||
                u.IndexNumber!.Contains(upper));
        }

        var total = await users.CountAsync(ct);

        var ordered = query.Sort switch
        {
            "name-desc" => users.OrderByDescending(u => u.FullName.ToUpper()),
            "email" => users.OrderBy(u => u.NormalizedEmail),
            "index" => users.OrderBy(u => u.IndexNumber == null).ThenBy(u => u.IndexNumber),
            "batch" => users.OrderBy(u => u.BatchId == null)
                .ThenBy(u => db.Batches.Where(b => b.Id == u.BatchId).Select(b => b.Name).FirstOrDefault()),
            "status" => users.OrderBy(u => u.DeactivatedAt != null),
            _ => users.OrderBy(u => u.FullName.ToUpper()),
        };

        var items = await ToItemsAsync(ordered
            .ThenBy(u => u.FullName).ThenBy(u => u.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize), ct);

        return new PagedResult<UserListItemDto>(items, query.Page, query.PageSize, total);
    }

    private async Task<List<UserListItemDto>> ToItemsAsync(IQueryable<ApplicationUser> users, CancellationToken ct)
    {
        var rows = await users
            .Select(u => new
            {
                u.Id,
                u.Email,
                u.FullName,
                u.BatchId,
                u.IndexNumber,
                u.DeactivatedAt,
                BatchName = db.Batches.Where(b => b.Id == u.BatchId).Select(b => b.Name).FirstOrDefault(),
                Roles = db.UserRoles.Where(ur => ur.UserId == u.Id)
                    .Join(db.Roles, ur => ur.RoleId, r => r.Id, (_, r) => r.Name!)
                    .ToList(),
                Lecturer = db.Lecturers.Where(l => l.UserId == u.Id)
                    .Select(l => new { l.Id, l.FullName }).FirstOrDefault(),
            })
            .ToListAsync(ct);

        return rows
            .Select(u => new UserListItemDto(
                u.Id, u.Email ?? string.Empty, u.FullName, u.Roles.Order().ToList(), u.BatchId, u.BatchName,
                u.Lecturer?.Id, u.Lecturer?.FullName, u.IndexNumber, u.DeactivatedAt is null))
            .ToList();
    }

    private async Task<UserListItemDto> ItemAsync(string id, CancellationToken ct) =>
        (await ToItemsAsync(db.Users.AsNoTracking().Where(u => u.Id == id), ct)).Single();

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

        var roles = Roles.Complete(request.Roles);
        var student = roles.Any(Roles.IsStudent);
        var batchId = student ? request.BatchId : null;
        var indexNumber = student ? UserAccountService.CleanIndexNumber(request.IndexNumber) : null;
        await accounts.EnsureIndexNumberFreeAsync(indexNumber, exceptUserId: null, ct);

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = !keycloakOptions.Value.Enabled,
            FullName = request.FullName.Trim(),
            BatchId = batchId,
            IndexNumber = indexNumber,
        };

        IdentityResult created;
        if (keycloakOptions.Value.Enabled)
        {
            // Keycloak keeps the password; this database keeps no password for the account.
            try
            {
                user.KeycloakId = await keycloakAdmin.CreateUserAsync(
                    email, user.FullName, request.Password, temporaryPassword: true, ct);
                if (roles.Contains(Roles.Admin))
                {
                    try { await keycloakAdmin.EnsureAdminOtpAsync(user.KeycloakId, ct); }
                    catch
                    {
                        await DeleteKeycloakAccountAsync(user);
                        throw;
                    }
                }
            }
            catch (KeycloakUserException ex) when (ex.Error == KeycloakUserError.Duplicate)
            {
                throw new ConflictException("DUPLICATE", "Email already used", ex.Message);
            }
            catch (KeycloakUserException ex) when (ex.Error == KeycloakUserError.InvalidPassword)
            {
                return IdentityProblem(IdentityResult.Failed(new IdentityError { Description = ex.Message }));
            }
            catch (KeycloakUserException ex)
            {
                throw new ServiceUnavailableException("KEYCLOAK_UNAVAILABLE", "Keycloak is not available",
                    $"The account was not created. {ex.Message}");
            }

            created = await userManager.CreateAsync(user);
        }
        else
        {
            created = await userManager.CreateAsync(user, request.Password);
        }

        if (!created.Succeeded)
        {
            // Mostly password rules, e.g. "Passwords must have at least one digit".
            await DeleteKeycloakAccountAsync(user);
            return IdentityProblem(created);
        }

        var addedRoles = await userManager.AddToRolesAsync(user, roles);
        if (!addedRoles.Succeeded)
        {
            await userManager.DeleteAsync(user);
            await DeleteKeycloakAccountAsync(user);
            return IdentityProblem(addedRoles);
        }

        var batchName = batchId is null
            ? null
            : await db.Batches.Where(b => b.Id == batchId).Select(b => b.Name).FirstOrDefaultAsync(ct);

        string? lecturerName = null;
        if (roles.Contains(Roles.Lecturer) && request.LecturerId is { } lecturerId)
        {
            lecturerName = await LinkAsync(user.Id, lecturerId, ct);
        }

        return StatusCode(StatusCodes.Status201Created,
            new UserListItemDto(user.Id, email, user.FullName, roles.Order().ToList(), batchId, batchName,
                lecturerName is null ? null : request.LecturerId, lecturerName, indexNumber));
    }

    /// <summary>Changes the name, roles, batch and index number. The email stays the same.</summary>
    [HttpPut("{id}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<UserListItemDto> Update(string id, UpdateUserRequest request, CancellationToken ct)
    {
        await accounts.UpdateAsync(ActorId, id, request, ct);
        return await ItemAsync(id, ct);
    }

    /// <summary>Stops the person signing in, or lets them in again. Works at once, even if they are signed in.</summary>
    [HttpPut("{id}/active")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<UserListItemDto> SetActive(string id, SetUserActiveRequest request, CancellationToken ct)
    {
        await accounts.SetActiveAsync(ActorId, id, request.Active, ct);
        return await ItemAsync(id, ct);
    }

    /// <summary>Deletes an account with no history. 409 IN_USE otherwise: deactivate it instead.</summary>
    [HttpDelete("{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(string id, CancellationToken ct)
    {
        await accounts.DeleteAsync(ActorId, id, ct);
        return NoContent();
    }

    private string ActorId =>
        userManager.GetUserId(User) ?? throw new UnauthorizedAccessException("The token has no user id.");

    /// <summary>
    /// Links a lecturer's account to their lecturer record, so they see their own timetable and
    /// dashboard. One record per account. Null unlinks.
    /// </summary>
    [HttpPut("{id}/lecturer")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<UserListItemDto> LinkLecturer(string id, LinkLecturerRequest request, CancellationToken ct)
    {
        var user = await userManager.FindByIdAsync(id)
                   ?? throw new RecordNotFoundException("User not found", $"User {id} does not exist.");

        var roles = await userManager.GetRolesAsync(user);
        if (request.LecturerId is not null && !roles.Contains(Roles.Lecturer))
        {
            throw new ConflictException("NOT_A_LECTURER", "Not a lecturer account",
                "Only an account with the Lecturer role can be linked to a lecturer record.");
        }

        // Unlink whatever this account was linked to before.
        var previous = await db.Lecturers.Where(l => l.UserId == user.Id).ToListAsync(ct);
        foreach (var lecturer in previous.Where(l => l.Id != request.LecturerId))
        {
            lecturer.UserId = null;
        }
        await db.SaveChangesAsync(ct);

        if (request.LecturerId is { } lecturerId)
        {
            await LinkAsync(user.Id, lecturerId, ct);
        }

        return await ItemAsync(id, ct);
    }

    /// <summary>Sets the lecturer record's account. 404 if the record is missing, 409 if another account has it.</summary>
    private async Task<string> LinkAsync(string userId, Guid lecturerId, CancellationToken ct)
    {
        var lecturer = await db.Lecturers.SingleOrDefaultAsync(l => l.Id == lecturerId, ct)
                       ?? throw new NotFoundException("Lecturer", lecturerId);

        if (lecturer.UserId is not null && lecturer.UserId != userId)
        {
            throw new ConflictException("LECTURER_LINKED", "Lecturer already has an account",
                $"{lecturer.FullName} is already linked to another account. Unlink that account first.");
        }

        lecturer.UserId = userId;
        await db.SaveChangesAsync(ct);
        return lecturer.FullName;
    }

    /// <summary>Undoes the Keycloak half of a create that failed here, so the email can be used again.</summary>
    private async Task DeleteKeycloakAccountAsync(ApplicationUser user)
    {
        if (user.KeycloakId is { } keycloakId)
        {
            await keycloakAdmin.DeleteUserAsync(keycloakId, CancellationToken.None);
        }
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
