using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Contracts.Changes;
using Timetable.Api.Data;
using Timetable.Api.Domain.Common;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Services.Halls;
using Timetable.Api.Services.Requests;

namespace Timetable.Api.Services.Changes;

/// <summary>
/// Moves the classes hit by a hall closure into the halls Member 4's plan proposes (Member 5).
/// Each class goes through the normal relocate, so it is clash checked again, kept in the
/// change history and its lecturer, batch and hall managers are told. Classes are independent:
/// one that can no longer move does not stop the others.
/// </summary>
public sealed class MaintenanceRelocationService(
    ApplicationDbContext db,
    MaintenanceImpactService impact,
    ClassChangeService changes)
{
    /// <summary>Ends a reason that was cut to fit <see cref="TextLimits.Reason"/>.</summary>
    private const string Ellipsis = "...";

    public async Task<ApplyRelocationResultDto> ApplyAsync(
        Caller caller, Guid maintenanceId, ApplyRelocationRequest input, CancellationToken ct)
    {
        var closure = await db.HallMaintenance.AsNoTracking()
                          .Where(m => m.Id == maintenanceId)
                          .Select(m => new { m.Reason, m.Hall.Building.ManagerId })
                          .FirstOrDefaultAsync(ct)
                      ?? throw new NotFoundException("Maintenance", maintenanceId);

        // Coordinators and admins may move any class; a hall manager only out of their own halls.
        if (!caller.IsApprover && closure.ManagerId != caller.UserId)
        {
            throw new RequestException(StatusCodes.Status403Forbidden, "NOT_YOUR_HALL", "Not your hall",
                "Only the manager of this hall's building, a coordinator or an admin can move its classes.");
        }

        var plan = await impact.PlanAsync(maintenanceId, ct);
        var wanted = input.OccurrenceIds?.ToHashSet();
        var reason = $"Hall closed for maintenance: {closure.Reason}";
        if (reason.Length > TextLimits.Reason)
        {
            reason = reason[..(TextLimits.Reason - Ellipsis.Length)] + Ellipsis;
        }

        var results = new List<RelocatedClassDto>();
        foreach (var move in plan.Moves.Where(m => wanted is null || wanted.Contains(m.Class.OccurrenceId)))
        {
            var c = move.Class;
            RelocatedClassDto Result(RelocationResult result, string? hall = null, string? message = null) => new(
                c.OccurrenceId, c.Date, c.StartTime, c.SubjectCode, c.BatchName, result, hall, message);

            if (move.NewHall is not { } hall)
            {
                results.Add(Result(RelocationResult.NotPlaced, message: move.Note));
                continue;
            }

            try
            {
                var outcome = await changes.RelocateAsync(
                    caller, c.OccurrenceId, new RelocateClassRequest(hall.HallId, reason), ct);
                results.Add(outcome.Saved is not null
                    ? Result(RelocationResult.Moved, hall.HallName)
                    : Result(RelocationResult.Failed, message: outcome.Clashes!.HardClashes[0].Message));
            }
            catch (ApiException ex)
            {
                results.Add(Result(RelocationResult.Failed, message: ex.Message));
            }
        }

        return new ApplyRelocationResultDto(
            maintenanceId,
            results.Count(r => r.Result == RelocationResult.Moved),
            results.Count(r => r.Result == RelocationResult.NotPlaced),
            results.Count(r => r.Result == RelocationResult.Failed),
            results);
    }
}
