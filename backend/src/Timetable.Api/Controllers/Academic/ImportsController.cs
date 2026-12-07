using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timetable.Api.Contracts.Academic;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Services.Academic;

namespace Timetable.Api.Controllers.Academic;

/// <summary>
/// CSV bulk import of subjects, batches or lecturers (Admin). Send the file as multipart/form-data in
/// a field named "file". ?mode=check (the default) only validates; ?mode=import saves every valid row.
/// Both return a row-by-row error report.
/// </summary>
[ApiController]
[Route("api/v1/imports")]
[Authorize(Roles = Roles.Admin)]
[Produces("application/json")]
public class ImportsController(ImportService imports) : ControllerBase
{
    [HttpPost("{kind}")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(ImportService.MaxFileBytes + 64 * 1024)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public Task<ImportReport> Import(
        string kind, IFormFile? file, [FromQuery] string mode = "check", CancellationToken ct = default) =>
        imports.ImportAsync(kind, file, mode, ct);

    /// <summary>The columns each kind of CSV needs, in order.</summary>
    [HttpGet("templates")]
    public IReadOnlyDictionary<string, string[]> Templates() => ImportService.Columns;
}
