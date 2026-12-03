using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Contracts.Halls;
using Timetable.Api.Data;
using Timetable.Api.Domain.Halls;
using Timetable.Application.Halls.Matching;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Services.Halls;

/// <summary>Turns a hall suggestion request into a search by <see cref="IHallMatcher"/>.</summary>
public sealed class HallSuggestionService(ApplicationDbContext db, IHallMatcher matcher)
{
    public async Task<IReadOnlyList<HallSuggestionDto>> FindAsync(HallSuggestionQuery query, CancellationToken ct)
    {
        // The validator has checked that date, start and end are given, and a batch or a number.
        var date = query.Date!.Value;
        var time = new TimeRange(
            SriLankaTime.ToUtc(date, query.Start!.Value), SriLankaTime.ToUtc(date, query.End!.Value));

        var students = query.Students
                       ?? await db.Batches.Where(b => b.Id == query.BatchId)
                           .Select(b => (int?)b.Size).FirstOrDefaultAsync(ct)
                       ?? throw new NotFoundException("Batch", query.BatchId!.Value);

        var matches = await matcher.FindAsync(new HallMatchRequest
        {
            Times = [time],
            Students = students,
            SessionType = query.SessionType,
            BatchId = query.BatchId,
            RequiredEquipmentIds = query.Equipment,
            ExcludedOccurrenceIds = query.ExcludeOccurrenceId is { } moving ? [moving] : []
        }, ct);

        return matches
            .Select(m => new HallSuggestionDto(
                m.HallId, m.Name, m.BuildingId, m.BuildingName,
                m.IsComputerLab ? HallType.ComputerLab : HallType.LectureHall,
                m.Capacity, m.SpareSeats, m.SameBuildingAsPreviousClass, m.BookingsThatDay))
            .ToList();
    }
}
