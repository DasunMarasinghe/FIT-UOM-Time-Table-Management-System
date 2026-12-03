using Timetable.Application.Academic;
using Timetable.Application.Timetable;
using Timetable.Application.Timetable.FreeSlots;
using Timetable.Domain.Timetable;
using static Timetable.UnitTests.Timetable.TestData;

namespace Timetable.UnitTests.Timetable;

public class FreeSlotFinderTests
{
    private static readonly DateOnly Week1 = Monday;           // 4 Jan 2027
    private static readonly DateOnly Week2 = Monday.AddDays(7);

    private readonly FakeOccurrenceReader _reader = new();

    /// <summary>A calendar of four teaching weeks starting on <see cref="Week1"/>.</summary>
    private sealed class FourWeekCalendar : IAcademicCalendar
    {
        public Task<IReadOnlyList<DateOnly>> GetClassDatesAsync(
            Guid semesterId, DayOfWeek day, Recurrence recurrence, DateOnly? onceDate = null,
            CancellationToken cancellationToken = default)
        {
            var offset = ((int)day + 6) % 7;
            IReadOnlyList<DateOnly> dates = Enumerable.Range(0, 4)
                .Where(week => recurrence switch
                {
                    Recurrence.OddWeeks => week % 2 == 0,   // weeks 1 and 3
                    Recurrence.EvenWeeks => week % 2 == 1,  // weeks 2 and 4
                    _ => true
                })
                .Select(week => Week1.AddDays(7 * week + offset))
                .ToList();

            return Task.FromResult(dates);
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private Task<IReadOnlyList<FreeSlot>> Find(
        TimeSpan? duration = null,
        Recurrence recurrence = Recurrence.Weekly,
        int? group = null,
        Guid? hall = null,
        bool online = false,
        int limit = 1000,
        DateOnly? from = null,
        DateOnly? to = null,
        DateTimeOffset? now = null,
        SessionType type = SessionType.Lecture) =>
        new FreeSlotFinder(new FourWeekCalendar(), _reader, new FixedClock(now ?? At("08:00", Week1.AddDays(-3))))
            .FindAsync(new FreeSlotRequest
            {
                SemesterId = Guid.NewGuid(),
                BatchId = BatchA,
                LecturerId = LecturerA,
                GroupNumber = group,
                HallId = hall,
                Duration = duration ?? TimeSpan.FromHours(2),
                Recurrence = recurrence,
                IsOnline = online,
                From = from,
                To = to,
                Limit = limit,
                SessionType = type
            });

    private static ScheduledClass Elsewhere(ScheduledClass c) =>
        c with { HallId = HallB, LecturerId = LecturerB, BatchId = BatchB };

    /// <summary>The same class in every week of the calendar.</summary>
    private static IEnumerable<ScheduledClass> EveryWeek(
        string start, string end, DayOfWeek day = DayOfWeek.Monday,
        Func<ScheduledClass, ScheduledClass>? change = null) =>
        Enumerable.Range(0, 4)
            .Select(week => Saved(start, end, Week1.AddDays(7 * week + ((int)day + 6) % 7)))
            .Select(c => change?.Invoke(c) ?? c);

    private static bool Has(IReadOnlyList<FreeSlot> slots, DayOfWeek day, string start) =>
        slots.Any(s => s.Day == day && s.Start == TimeOnly.Parse(start));

    [Fact]
    public async Task An_empty_timetable_offers_the_earliest_monday_slot_first()
    {
        var slots = await Find();

        var best = slots[0];
        Assert.Equal(DayOfWeek.Monday, best.Day);
        Assert.Equal(new TimeOnly(8, 15), best.Start);
        Assert.Equal(new TimeOnly(10, 15), best.End);
        Assert.Equal(Week1, best.FirstDate);
        Assert.Equal(4, best.DateCount);
        Assert.Single(_reader.Queries);
    }

    [Fact]
    public async Task Slots_respect_the_day_limits_lunch_and_union_hour()
    {
        foreach (var hours in new[] { 1, 2 })
        {
            var slots = await Find(TimeSpan.FromHours(hours));

            Assert.NotEmpty(slots);
            Assert.All(slots, s =>
            {
                Assert.True(s.Start >= TeachingDayRules.DayStart);
                Assert.True(s.End <= TeachingDayRules.DayEnd);
                Assert.False(TeachingDayRules.OverlapsLunch(s.Start, s.End));
                Assert.False(TeachingDayRules.OverlapsUnionHour(s.Day, s.Start, s.End));
            });
            Assert.False(Has(slots, DayOfWeek.Thursday, "10:30"));
            Assert.True(Has(slots, DayOfWeek.Wednesday, "10:30"));
            Assert.True(Has(slots, DayOfWeek.Friday, "17:30")); // ends at exactly 19:30
        }
    }

    [Fact]
    public async Task A_lecturer_who_is_busy_all_week_has_no_slot()
    {
        foreach (var day in new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday })
        {
            _reader.Classes.AddRange(EveryWeek("08:15", "12:30", day, c => Elsewhere(c) with { LecturerId = LecturerA }));
            _reader.Classes.AddRange(EveryWeek("13:15", "19:30", day, c => Elsewhere(c) with { LecturerId = LecturerA }));
        }

        Assert.Empty(await Find());
    }

    [Fact]
    public async Task A_slot_busy_only_in_even_weeks_is_not_offered_for_a_weekly_class()
    {
        _reader.Classes.Add(Elsewhere(Saved("08:15", "10:15", Week2)) with { LecturerId = LecturerA });

        Assert.False(Has(await Find(recurrence: Recurrence.Weekly), DayOfWeek.Monday, "08:15"));
        Assert.False(Has(await Find(recurrence: Recurrence.EvenWeeks), DayOfWeek.Monday, "08:15"));
        Assert.True(Has(await Find(recurrence: Recurrence.OddWeeks), DayOfWeek.Monday, "08:15"));
    }

    [Fact]
    public async Task A_batch_needs_a_gap_after_a_two_hour_class_unless_the_new_class_is_online()
    {
        _reader.Classes.AddRange(EveryWeek("08:15", "10:15", change: c => Elsewhere(c) with { BatchId = BatchA }));

        var slots = await Find(TimeSpan.FromHours(1));
        Assert.False(Has(slots, DayOfWeek.Monday, "10:15"));
        Assert.True(Has(slots, DayOfWeek.Monday, "10:30"));

        Assert.True(Has(await Find(TimeSpan.FromHours(1), online: true), DayOfWeek.Monday, "10:15"));
    }

    [Fact]
    public async Task A_one_hour_class_needs_no_gap()
    {
        _reader.Classes.AddRange(EveryWeek("08:15", "09:15", change: c => Elsewhere(c) with { BatchId = BatchA }));

        Assert.True(Has(await Find(TimeSpan.FromHours(1)), DayOfWeek.Monday, "09:15"));
    }

    [Fact]
    public async Task Another_group_does_not_block_a_slot_but_the_whole_batch_does()
    {
        _reader.Classes.AddRange(EveryWeek("08:15", "10:15",
            change: c => Elsewhere(c) with { BatchId = BatchA, GroupNumber = 1 }));

        Assert.True(Has(await Find(group: 2), DayOfWeek.Monday, "08:15"));
        Assert.False(Has(await Find(group: 1), DayOfWeek.Monday, "08:15"));
        Assert.False(Has(await Find(group: null), DayOfWeek.Monday, "08:15"));
    }

    [Fact]
    public async Task A_slot_next_to_the_batchs_class_ranks_above_an_earlier_but_isolated_one()
    {
        _reader.Classes.AddRange(EveryWeek("08:15", "09:15", DayOfWeek.Wednesday,
            c => Elsewhere(c) with { BatchId = BatchA }));

        var best = (await Find(TimeSpan.FromHours(1)))[0];

        Assert.Equal(DayOfWeek.Wednesday, best.Day);
        Assert.Equal(new TimeOnly(9, 15), best.Start);
        Assert.Contains("Right after IN2103", best.Reasons);
        Assert.True(best.Score > 90);
    }

    [Fact]
    public async Task The_limit_caps_the_number_of_slots()
    {
        Assert.Equal(3, (await Find(limit: 3)).Count);
    }

    [Fact]
    public async Task A_busy_hall_removes_its_times_only_when_a_hall_is_given()
    {
        _reader.Classes.AddRange(EveryWeek("08:15", "10:15",
            change: c => Elsewhere(c) with { HallId = HallA }));

        Assert.False(Has(await Find(hall: HallA), DayOfWeek.Monday, "08:15"));
        Assert.True(Has(await Find(hall: HallB), DayOfWeek.Monday, "08:15"));
        Assert.True(Has(await Find(), DayOfWeek.Monday, "08:15"));
    }

    [Fact]
    public async Task A_one_off_search_returns_each_date_in_the_range()
    {
        var slots = await Find(
            recurrence: Recurrence.Once, from: Week1.AddDays(1), to: Week1.AddDays(2)); // Tue and Wed

        Assert.All(slots, s => Assert.Equal(1, s.DateCount));
        Assert.All(slots, s => Assert.Contains(s.Day, new[] { DayOfWeek.Tuesday, DayOfWeek.Wednesday }));
        Assert.Contains(slots, s => s.FirstDate == Week1.AddDays(1));
        Assert.Contains(slots, s => s.FirstDate == Week1.AddDays(2));
    }

    [Fact]
    public async Task Past_dates_are_not_offered()
    {
        var saturday = At("12:00", Week1.AddDays(5));

        var slots = await Find(now: saturday);

        Assert.All(slots, s => Assert.True(s.FirstDate >= Week2));
        Assert.All(slots, s => Assert.Equal(3, s.DateCount));
    }

    [Fact]
    public async Task A_search_with_no_teaching_dates_does_not_query()
    {
        var slots = await Find(recurrence: Recurrence.Once, from: Week1.AddDays(5), to: Week1.AddDays(6)); // weekend

        Assert.Empty(slots);
        Assert.Empty(_reader.Queries);
    }

    [Fact]
    public async Task Invalid_requests_are_refused()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Find(TimeSpan.FromMinutes(90)));         // lecture length
        await Assert.ThrowsAsync<ArgumentException>(() => Find(TimeSpan.FromMinutes(40), type: SessionType.Lab));
        await Assert.ThrowsAsync<ArgumentException>(() => Find(recurrence: Recurrence.Once));      // no dates
        await Assert.ThrowsAsync<ArgumentException>(() => Find(limit: 0));

        Assert.NotEmpty(await Find(TimeSpan.FromMinutes(90), type: SessionType.Lab));
    }
}
