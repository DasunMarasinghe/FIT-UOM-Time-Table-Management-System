using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Audit;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Services.Audit;

namespace Timetable.Api.Controllers.Audit;

/// <summary>Audit Log (Member 1): who changed what, newest first. Admins only, read only.</summary>
[ApiController]
[Authorize(Roles = Roles.Admin)]
[Route("api/v1/audit-log")]
[Produces("application/json")]
public sealed class AuditLogController(AuditLogService service) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<AuditEntryDto>> List([FromQuery] AuditQuery query, CancellationToken ct) =>
        service.ListAsync(query, ct);
}
