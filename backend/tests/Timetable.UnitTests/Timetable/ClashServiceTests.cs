using Timetable.Application.Halls;
using Timetable.Application.Timetable.Clashes;
using Timetable.Domain.Timetable;
using static Timetable.UnitTests.Timetable.TestData;

namespace Timetable.UnitTests.Timetable;

public class ClashServiceTests
{
    private readonly FakeOccurrenceReader _reader = new();
    private readonly FakeResourceFacts _facts = new();
    private readonly FakeWorkload _workload = new();

    private Task<ClashResult> Check(params ProposedClass[] classes) =>
        Check(new ClashCheckRequest(classes));

    private Task<ClashResult> Check(ClashCheckRequest request) =>
        new ClashService(_reader, _facts, _workload).CheckAsync(request);

    [Fact]
    public async Task A_free_slot_has_no_problems()
    {
        var result = await Check(Proposed("08:15", "09:15"));

        Assert.False(result.HasHardClashes);
        Assert.Empty(result.Warnings);
    }

    [Theory]
    [InlineData(SharedResource.Hall, "HALL_CLASH", "Hall A is booked for")]
    [InlineData(SharedResource.Lecturer, "LECTURER_CLASH", "Lecturer A is already teaching")]
    [InlineData(SharedResource.Batch, "BATCH_CLASH", "The batch already has")]
    public async Task Each_shared_resource_causes_its_own_clash(
        SharedResource shared, string code, string message)
    {
        var saved = Saved("08:15", "09:15");
        _reader.Classes.Add(saved);

        var other = Proposed("08:15", "09:15").WithOtherResources();
        var proposed = shared switch
        {
            SharedResource.Hall => other with { HallId = HallA },
            SharedResource.Lecturer => other with { LecturerId = LecturerA },
            _ => other with { BatchId = BatchA }
        };

        var result = await Check(proposed);

        var clash = Assert.Single(result.HardClashes);
        Assert.Equal(code, clash.Code);
        Assert.Equal(shared, clash.Resource);
        Assert.Equal(saved.OccurrenceId, clash.OtherOccurrenceId);
        Assert.Equal($"{message} IN2103, Mon 4 Jan, 08:15–09:15.", clash.Message);
    }

    [Fact]
    public async Task Rooms_of_the_same_CA_exam_do_not_clash_on_lecturer_or_batch()
    {
        var exam = Guid.NewGuid();
        // Room 1 is saved; room 2 has the same lecturer, batch and time, in another hall.
        _reader.Classes.Add(Saved("08:15", "09:45") with { ExamBookingId = exam });

        var result = await Check(Proposed("08:15", "09:45") with { HallId = HallB, ExamBookingId = exam });

        Assert.Empty(result.HardClashes);
    }

    [Fact]
    public async Task Proposed_rooms_of_one_CA_exam_do_not_clash_with_each_other()
    {
        var exam = Guid.NewGuid();

        var result = await Check(
            Proposed("08:15", "09:45") with { ExamBookingId = exam },
            Proposed("08:15", "09:45") with { HallId = HallB, ExamBookingId = exam });

        Assert.Empty(result.HardClashes);
    }

    [Fact]
    public async Task A_CA_exam_room_still_clashes_on_its_hall_and_with_other_exams()
    {
        var exam = Guid.NewGuid();
        _reader.Classes.Add(Saved("08:15", "09:45") with { ExamBookingId = exam });

        // The same hall twice, even within one exam, is a hall clash.
        var sameHall = await Check(Proposed("08:15", "09:45") with { ExamBookingId = exam });
        Assert.Equal([SharedResource.Hall], sameHall.HardClashes.Select(c => c.Resource));

        // Another exam with the same lecturer and batch clashes as usual.
        var otherExam = await Check(Proposed("08:15", "09:45") with { HallId = HallB, ExamBookingId = Guid.NewGuid() });
        Assert.Equal([SharedResource.Lecturer, SharedResource.Batch], otherExam.HardClashes.Select(c => c.Resource).Order());
    }

    [Theory]
    [InlineData("08:15", "09:15", "09:15", "10:15")]  // 1 hour, then back to back
    [InlineData("08:15", "09:15", "09:15", "11:15")]  // 1 hour, then 2 hours
    [InlineData("08:15", "10:15", "10:30", "12:30")]  // 2 hours, then exactly 15 minutes
    public async Task Classes_with_enough_space_between_them_are_allowed(
        string savedStart, string savedEnd, string start, string end)
    {
        _reader.Classes.Add(Saved(savedStart, savedEnd));

        var result = await Check(Proposed(start, end));

        Assert.False(result.HasHardClashes);
    }

    [Theory]
    [InlineData("10:15", "11:15")]
    [InlineData("10:29", "11:29")]
    public async Task A_class_too_soon_after_a_two_hour_class_is_blocked(string start, string end)
    {
        _reader.Classes.Add(Saved("08:15", "10:15"));

        var result = await Check(Proposed(start, end));

        Assert.Equal(3, result.HardClashes.Count); // hall, lecturer and batch
        Assert.All(result.HardClashes, c => Assert.Equal("GAP_REQUIRED", c.Code));
        Assert.Contains(result.HardClashes, c => c.Message ==
            "Hall A needs a 15-minute gap between this class and IN2103, Mon 4 Jan, 08:15–10:15.");
    }

    [Fact]
    public async Task A_two_hour_class_too_soon_before_a_saved_class_is_blocked()
    {
        _reader.Classes.Add(Saved("10:15", "11:15"));

        var result = await Check(Proposed("08:15", "10:15"));

        Assert.All(result.HardClashes, c => Assert.Equal(HardClashType.GapRequired, c.Type));
        Assert.NotEmpty(result.HardClashes);
    }

    [Fact]
    public async Task A_long_lab_also_needs_a_gap_after_it()
    {
        _reader.Classes.Add(Saved("08:15", "11:15"));

        var result = await Check(Proposed("11:15", "12:15"));

        Assert.Contains(result.HardClashes, c => c.Type == HardClashType.GapRequired);
    }

    [Fact]
    public async Task The_gap_rule_ignores_classes_with_nothing_in_common()
    {
        _reader.Classes.Add(Saved("08:15", "10:15"));

        var result = await Check(Proposed("10:15", "11:15").WithOtherResources());

        Assert.False(result.HasHardClashes);
    }

    [Theory]
    [InlineData("08:00", "09:00", "OUTSIDE_TEACHING_HOURS")]
    [InlineData("12:00", "13:00", "LUNCH_INTERVAL")]
    [InlineData("13:00", "14:00", "LUNCH_INTERVAL")]
    public async Task A_class_outside_the_teaching_day_is_blocked(
        string start, string end, string code)
    {
        var result = await Check(Proposed(start, end));

        Assert.Equal(code, Assert.Single(result.HardClashes).Code);
    }

    [Theory]
    [InlineData("2027-01-07", "10:30", "11:30", "UNION_HOUR")]          // Thursday
    [InlineData("2027-01-07", "11:30", "12:30", "UNION_HOUR")]
    [InlineData("2027-01-09", "08:15", "09:15", "OUTSIDE_TEACHING_HOURS")] // Saturday
    [InlineData("2027-01-04", "18:30", "19:45", "OUTSIDE_TEACHING_HOURS")] // after 19:30
    public async Task Union_hour_weekends_and_late_classes_are_blocked(
        string date, string start, string end, string code)
    {
        var result = await Check(Proposed(start, end, DateOnly.Parse(date)));

        Assert.Equal(code, Assert.Single(result.HardClashes).Code);
    }

    [Theory]
    [InlineData("2027-01-07", "09:15", "10:15")] // Thursday, before Union Hour
    [InlineData("2027-01-07", "13:15", "15:15")] // Thursday afternoon
    [InlineData("2027-01-04", "17:30", "19:30")] // ends exactly at 19:30
    public async Task Times_just_outside_the_limits_are_allowed(string date, string start, string end)
    {
        var result = await Check(Proposed(start, end, DateOnly.Parse(date)));

        Assert.False(result.HasHardClashes);
    }

    [Fact]
    public async Task Different_groups_of_a_batch_can_meet_at_the_same_time()
    {
        _reader.Classes.Add(Saved("08:15", "10:15") with
        {
            HallId = HallB,
            LecturerId = LecturerB,
            GroupNumber = 1
        });

        var result = await Check(Proposed("08:15", "10:15") with { GroupNumber = 2 });

        Assert.False(result.HasHardClashes);
    }

    [Theory]
    [InlineData(1, null)]
    [InlineData(null, 1)]
    [InlineData(3, 3)]
    public async Task A_group_clashes_with_its_own_group_and_the_whole_batch(int? saved, int? proposed)
    {
        _reader.Classes.Add(Saved("08:15", "10:15") with
        {
            HallId = HallB,
            LecturerId = LecturerB,
            GroupNumber = saved
        });

        var result = await Check(Proposed("08:15", "10:15") with { GroupNumber = proposed });

        var clash = Assert.Single(result.HardClashes);
        Assert.Equal("BATCH_CLASH", clash.Code);
    }

    [Fact]
    public async Task Groups_also_need_the_gap_after_a_two_hour_class()
    {
        _reader.Classes.Add(Saved("08:15", "10:15") with
        {
            HallId = HallB,
            LecturerId = LecturerB,
            GroupNumber = 1
        });

        var result = await Check(Proposed("10:15", "11:15") with { GroupNumber = 1 });

        var clash = Assert.Single(result.HardClashes);
        Assert.Equal("GAP_REQUIRED", clash.Code);
        Assert.StartsWith("Group G1 of the batch needs a 15-minute gap", clash.Message);
    }

    [Fact]
    public async Task No_gap_is_needed_when_the_next_class_is_online()
    {
        _reader.Classes.Add(Saved("15:30", "17:30"));

        var result = await Check(Proposed("17:30", "19:30") with { IsOnline = true });

        Assert.False(result.HasHardClashes);
    }

    [Fact]
    public async Task No_gap_is_needed_after_an_online_class()
    {
        _reader.Classes.Add(Saved("08:15", "10:15") with { IsOnline = true });

        var result = await Check(Proposed("10:15", "11:15"));

        Assert.False(result.HasHardClashes);
    }

    [Fact]
    public async Task An_online_class_still_cannot_overlap()
    {
        _reader.Classes.Add(Saved("08:15", "10:15"));

        var result = await Check(Proposed("09:15", "10:15") with { IsOnline = true });

        Assert.Equal(3, result.HardClashes.Count);
    }

    [Fact]
    public async Task A_cancelled_class_does_not_block_its_slot()
    {
        _reader.Classes.Add(
            Saved("08:15", "09:15") with { Status = OccurrenceStatus.Cancelled });

        var result = await Check(Proposed("08:15", "09:15"));

        Assert.False(result.HasHardClashes);
    }

    [Fact]
    public async Task A_moved_class_still_blocks_its_slot()
    {
        _reader.Classes.Add(Saved("08:15", "09:15") with { Status = OccurrenceStatus.Moved });

        var result = await Check(Proposed("08:15", "09:15"));

        Assert.True(result.HasHardClashes);
    }

    [Fact]
    public async Task A_class_being_changed_does_not_clash_with_itself()
    {
        var saved = Saved("08:15", "09:15");
        _reader.Classes.Add(saved);

        var result = await Check(
            Proposed("08:15", "09:15") with { OccurrenceId = saved.OccurrenceId });

        Assert.False(result.HasHardClashes);
        Assert.Contains(saved.OccurrenceId, _workload.LastExcluded);
    }

    [Fact]
    public async Task Replaced_classes_are_ignored()
    {
        var saved = Saved("08:15", "09:15");
        _reader.Classes.Add(saved);

        var result = await Check(new ClashCheckRequest(
            [Proposed("08:15", "09:15")], [saved.OccurrenceId]));

        Assert.False(result.HasHardClashes);
        Assert.Contains(saved.OccurrenceId, _reader.Queries[0].ExcludedOccurrenceIds);
    }

    [Fact]
    public async Task Proposed_classes_are_checked_against_each_other()
    {
        var first = Proposed("08:15", "09:15").WithOtherResources() with { HallId = HallA };
        var second = Proposed("08:15", "09:15");

        var result = await Check(first, second);

        var clash = Assert.Single(result.HardClashes);
        Assert.Equal(HardClashType.Hall, clash.Type);
        Assert.Null(clash.OtherOccurrenceId);
    }

    [Fact]
    public async Task The_gap_rule_applies_among_proposed_classes()
    {
        // Listed out of order on purpose.
        var result = await Check(Proposed("10:15", "11:15"), Proposed("08:15", "10:15"));

        Assert.Equal(3, result.HardClashes.Count);
        Assert.All(result.HardClashes, c => Assert.Equal(HardClashType.GapRequired, c.Type));
    }

    [Fact]
    public async Task A_semester_of_classes_loads_saved_classes_once()
    {
        var proposed = Enumerable.Range(0, 15)
            .Select(week => Proposed("08:15", "09:15", Monday.AddDays(7 * week)))
            .ToArray();
        _reader.Classes.Add(Saved("08:15", "09:15", Monday.AddDays(7 * 14)));

        var result = await Check(proposed);

        Assert.Single(_reader.Queries);
        Assert.Equal(3, result.HardClashes.Count); // only the last week clashes
    }

    [Fact]
    public async Task An_empty_request_does_not_query()
    {
        var result = await Check();

        Assert.False(result.HasHardClashes);
        Assert.Empty(_reader.Queries);
    }

    [Theory]
    [InlineData(100, false)]
    [InlineData(101, true)]
    public async Task Warns_when_the_hall_is_too_small(int students, bool warned)
    {
        var result = await Check(
            Proposed("08:15", "09:15") with { ExpectedStudents = students });

        Assert.Equal(warned, result.Warnings.Any(w => w.Type == ClashWarningType.HallTooSmall));
        Assert.False(result.HasHardClashes);
    }

    [Fact]
    public async Task Warns_when_equipment_is_missing()
    {
        var result = await Check(
            Proposed("08:15", "09:15") with { RequiredEquipmentIds = [Guid.NewGuid()] });

        Assert.Equal(ClashWarningType.MissingEquipment, Assert.Single(result.Warnings).Type);
    }

    [Theory]
    [InlineData("08:15", "10:15", true, false)]  // opening window contains the class
    [InlineData("09:00", "17:00", true, true)]   // class starts before the hall opens
    [InlineData("09:00", "10:00", false, true)]  // overlaps a closed window
    [InlineData("09:15", "10:15", false, false)] // closed window only touches
    public async Task Warns_when_the_hall_is_closed(
        string from, string to, bool available, bool warned)
    {
        _facts.Halls[HallA] = _facts.Halls[HallA] with
        {
            Availability =
            [
                new(DayOfWeek.Monday, TimeOnly.Parse(from), TimeOnly.Parse(to), available)
            ]
        };

        var result = await Check(Proposed("08:15", "09:15"));

        Assert.Equal(warned, result.Warnings.Any(w => w.Type == ClashWarningType.HallClosed));
    }

    [Fact]
    public async Task An_expired_availability_window_is_ignored()
    {
        _facts.Halls[HallA] = _facts.Halls[HallA] with
        {
            Availability =
            [
                new(DayOfWeek.Monday, new(8, 15), new(17, 0), false,
                    EffectiveTo: Monday.AddDays(-1))
            ]
        };

        var result = await Check(Proposed("08:15", "09:15"));

        Assert.Empty(result.Warnings);
    }

    [Fact]
    public async Task Warns_when_the_hall_is_under_maintenance()
    {
        _facts.Halls[HallA] = _facts.Halls[HallA] with
        {
            Maintenance = [new MaintenancePeriod(At("09:00"), At("11:00"), "Projector repair")]
        };

        var result = await Check(Proposed("08:15", "09:15"));

        var warning = Assert.Single(result.Warnings);
        Assert.Equal(ClashWarningType.Maintenance, warning.Type);
        Assert.Contains("Projector repair", warning.Message);
    }

    [Fact]
    public async Task Warns_when_the_lecturer_is_unavailable()
    {
        _facts.Lecturers[LecturerA] = _facts.Lecturers[LecturerA] with
        {
            Availability = [new(DayOfWeek.Monday, new(8, 15), new(12, 30), false)]
        };

        var result = await Check(Proposed("08:15", "09:15"));

        Assert.Equal(ClashWarningType.LecturerUnavailable, Assert.Single(result.Warnings).Type);
    }

    [Fact]
    public async Task Equipment_present_and_periods_that_only_touch_raise_no_warning()
    {
        var projector = Guid.NewGuid();
        _facts.Halls[HallA] = _facts.Halls[HallA] with
        {
            EquipmentIds = new HashSet<Guid> { projector },
            Maintenance = [new MaintenancePeriod(At("09:15"), At("11:00"), "Repair")]
        };
        _facts.Lecturers[LecturerA] = _facts.Lecturers[LecturerA] with
        {
            Availability = [new(DayOfWeek.Monday, new(9, 15), new(12, 30), false)]
        };

        var result = await Check(
            Proposed("08:15", "09:15") with { RequiredEquipmentIds = [projector] });

        Assert.Empty(result.Warnings);
    }

    [Theory]
    [InlineData(18, false)] // reaches the limit exactly
    [InlineData(19, true)]
    public async Task Warns_when_the_lecturer_goes_over_weekly_hours(int booked, bool warned)
    {
        _workload.Booked = TimeSpan.FromHours(booked);

        var result = await Check(Proposed("08:15", "10:15"));

        Assert.Equal(
            warned, result.Warnings.Any(w => w.Type == ClashWarningType.OverWeeklyHours));
    }

    [Fact]
    public async Task Weekly_hours_add_up_proposed_classes_and_warn_once()
    {
        _workload.Maximum = TimeSpan.FromHours(3);

        var result = await Check(
            Proposed("08:15", "10:15"),
            Proposed("13:15", "15:15", Monday.AddDays(1)));

        var warning = Assert.Single(result.Warnings);
        Assert.Equal(
            "Lecturer A would have 4 hours in the week of 4 Jan; the limit is 3.",
            warning.Message);
    }
}
