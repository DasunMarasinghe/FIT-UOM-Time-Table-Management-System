using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timetable.Api.Contracts.Reports;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Services.Reports;

namespace Timetable.Api.Controllers.Reports;

/// <summary>
/// Reports for Coordinator and Admin (Member 5; screens 07 and 39). Each one is JSON for the
/// screen, or a file with ?format=csv or ?format=pdf.
/// </summary>
[ApiController]
[Authorize(Roles = Roles.Coordinator + "," + Roles.Admin)]
[Route("api/v1/reports")]
public class ReportsController(ReportService reports) : ControllerBase
{
    [HttpGet("utilisation")]
    [ProducesResponseType<UtilisationReportDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Utilisation([FromQuery] ReportQuery query, CancellationToken ct)
    {
        var report = await reports.UtilisationAsync(query, ct);
        return Result(query, report, () => ReportExport.Utilisation(report), "hall-utilisation");
    }

    [HttpGet("changes")]
    [ProducesResponseType<ChangeReportDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Changes([FromQuery] ReportQuery query, CancellationToken ct)
    {
        var report = await reports.ChangesAsync(query, ct);
        return Result(query, report, () => ReportExport.Changes(report), "timetable-changes");
    }

    [HttpGet("workload")]
    public async Task<IActionResult> Workload([FromQuery] ReportQuery query, CancellationToken ct)
    {
        var (period, lecturers) = await reports.WorkloadAsync(query, ct);
        return Result(
            query, new { period, lecturers }, () => ReportExport.Workload(period, lecturers), "lecturer-workload");
    }

    private IActionResult Result(ReportQuery query, object json, Func<ReportTable> table, string name) =>
        query.Format?.ToLowerInvariant() switch
        {
            "csv" => File(ReportExport.ToCsv(table()), "text/csv; charset=utf-8", $"{name}.csv"),
            "pdf" => File(ReportExport.ToPdf(table()), "application/pdf", $"{name}.pdf"),
            _ => Ok(json),
        };
}
