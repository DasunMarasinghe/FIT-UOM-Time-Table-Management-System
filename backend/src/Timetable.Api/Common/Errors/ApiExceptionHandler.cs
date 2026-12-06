using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Timetable.Api.Common.Errors;

/// <summary>
/// Maps known exceptions to ProblemDetails with an extra "code", as the API plan specifies:
/// { "status": 409, "title": "Duplicate record", "code": "DUPLICATE", "detail": "..." }
/// </summary>
public sealed class ApiExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        (int Status, string Title, string Code, string Detail) mapped = exception switch
        {
            ApiException e => (e.Status, e.Title, e.Code, e.Message),

            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg } =>
                (StatusCodes.Status409Conflict, "Duplicate record", "DUPLICATE",
                    $"A record with the same unique value already exists.{DuplicateHint(pg.ConstraintName)}"),

            // Database constraint names are not shown: they reveal the internal schema.
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation } } =>
                (StatusCodes.Status409Conflict, "Related record problem", "IN_USE",
                    "The change breaks a link between records."),

            // Member 3: the occurrences exclusion constraints. The API checks clashes first,
            // so this only happens when two people save at the same moment.
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.ExclusionViolation } pg } =>
                (StatusCodes.Status409Conflict, "Timetable clash", ClashCode(pg.ConstraintName),
                    "Another class was saved for the same time just now. Check the timetable and try again."),

            _ => (0, "", "", "")
        };

        if (mapped.Status == 0) return false;

        var problem = new ProblemDetails
        {
            Status = mapped.Status,
            Title = mapped.Title,
            Detail = mapped.Detail,
            Instance = httpContext.Request.Path
        };
        problem.Extensions["code"] = mapped.Code;

        httpContext.Response.StatusCode = mapped.Status;
        await httpContext.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json", cancellationToken);
        return true;
    }

    private static string ClashCode(string? constraint) => constraint switch
    {
        "ex_occurrences_hall" => "HALL_CLASH",
        "ex_occurrences_lecturer" => "LECTURER_CLASH",
        "ex_occurrences_batch" => "BATCH_CLASH",
        _ => "CLASH"
    };

    private static string DuplicateHint(string? constraint) =>
        constraint == "ux_semesters_single_active" ? " Only one semester can be ACTIVE." : string.Empty;
}
