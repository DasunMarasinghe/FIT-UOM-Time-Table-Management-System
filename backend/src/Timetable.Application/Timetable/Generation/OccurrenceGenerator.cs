using Timetable.Application.Academic;
using Timetable.Domain.Timetable;

namespace Timetable.Application.Timetable.Generation;

/// <summary>What a session's offering and allocation say about its classes.</summary>
public sealed record SessionContext(Guid SemesterId, Guid BatchId, Guid LecturerId);

/// <summary>Turns a weekly pattern into dated classes. Saving them is the caller's job.</summary>
public sealed class OccurrenceGenerator(IAcademicCalendar calendar)
{
    public async Task<IReadOnlyList<Occurrence>> GenerateAsync(
        Session session,
        SessionContext context,
        CancellationToken cancellationToken = default)
    {
        var dates = await calendar.GetClassDatesAsync(
            context.SemesterId,
            session.DayOfWeek,
            session.Recurrence,
            session.OnceDate,
            cancellationToken);

        return dates
            .Order()
            .Select(date => new Occurrence
            {
                Id = Guid.NewGuid(),
                SessionId = session.Id,
                Date = date,
                StartsAt = SriLankaTime.ToUtc(date, session.StartTime),
                EndsAt = SriLankaTime.ToUtc(date, session.EndTime),
                HallId = session.HallId,
                LecturerId = context.LecturerId,
                BatchId = context.BatchId,
                GroupNumber = session.GroupNumber,
                IsOnline = session.IsOnline
            })
            .ToList();
    }
}
