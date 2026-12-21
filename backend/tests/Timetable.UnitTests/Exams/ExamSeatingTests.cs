using Timetable.Application.Exams;

namespace Timetable.UnitTests.Exams;

public class ExamSeatingTests
{
    private static readonly Guid Lab2 = Guid.NewGuid();
    private static readonly Guid Lab3 = Guid.NewGuid();
    private static readonly Guid AiLab = Guid.NewGuid();

    /// <summary>Index numbers of the 2024 intake: 244001A, 244002B, ...</summary>
    private static string Index(int n) => $"24{4000 + n}{(char)('A' + (n - 1) % 26)}";

    private static List<ExamStudent> Batch(int count) =>
        Enumerable.Range(1, count).Select(n => new ExamStudent($"user-{n}", $"Student {n:000}", Index(n))).ToList();

    private static SeatingRoom Room(Guid id, int capacity, int? usable = null) => new(id, capacity, usable ?? capacity);

    [Fact]
    public void The_worked_example_seats_150_students_in_three_labs_by_index_number()
    {
        var plan = ExamSeating.Seat(Batch(150), [Room(Lab2, 60), Room(Lab3, 60), Room(AiLab, 40)]);

        Assert.Equal([60, 60, 30], plan.Rooms.Select(r => r.StudentCount));
        Assert.Equal((Index(1), Index(60)), (plan.Rooms[0].FirstIndex, plan.Rooms[0].LastIndex));
        Assert.Equal((Index(61), Index(120)), (plan.Rooms[1].FirstIndex, plan.Rooms[1].LastIndex));
        Assert.Equal((Index(121), Index(150)), (plan.Rooms[2].FirstIndex, plan.Rooms[2].LastIndex));
        Assert.Empty(plan.Unseated);
    }

    [Fact]
    public void Every_student_is_seated_exactly_once_and_the_ranges_are_in_order()
    {
        var students = Batch(137);
        var shuffled = students.OrderBy(_ => Random.Shared.Next()).ToList();

        var plan = ExamSeating.Seat(shuffled, [Room(Lab2, 60), Room(Lab3, 50), Room(AiLab, 40)]);

        var seated = plan.Rooms.SelectMany(r => r.Students).Select(s => s.StudentId).ToList();
        Assert.Equal(students.Select(s => s.StudentId), seated);

        for (var i = 1; i < plan.Rooms.Count; i++)
        {
            Assert.True(string.CompareOrdinal(plan.Rooms[i - 1].LastIndex, plan.Rooms[i].FirstIndex) < 0);
        }

        Assert.All(plan.Rooms, r => Assert.True(r.StudentCount <= r.Capacity));
    }

    [Fact]
    public void Students_with_no_index_number_are_reported_and_not_seated()
    {
        var students = Batch(10);
        students.Add(new ExamStudent("late-1", "Late Student", null));
        students.Add(new ExamStudent("late-2", "Another Student", "  "));

        var plan = ExamSeating.Seat(students, [Room(Lab2, 60)]);

        Assert.Equal(10, plan.Rooms.Single().StudentCount);
        Assert.Equal(["Another Student", "Late Student"], plan.Unseated.Select(s => s.Name));
    }

    [Fact]
    public void Rooms_are_filled_up_to_their_usable_seats_first()
    {
        // 10% margin: 54 usable seats in each lab of 60.
        var plan = ExamSeating.Seat(Batch(100), [Room(Lab2, 60, 54), Room(Lab3, 60, 54)]);

        Assert.Equal([54, 46], plan.Rooms.Select(r => r.StudentCount));
    }

    [Fact]
    public void A_small_remainder_goes_into_the_spare_seats_of_the_last_room()
    {
        var plan = ExamSeating.Seat(Batch(112), [Room(Lab2, 60, 54), Room(Lab3, 60, 54)]);

        Assert.Equal([54, 58], plan.Rooms.Select(r => r.StudentCount));
        Assert.Equal(Index(55), plan.Rooms[1].FirstIndex);
    }

    [Fact]
    public void When_the_last_room_is_full_the_room_before_it_takes_the_rest()
    {
        var plan = ExamSeating.Seat(Batch(118), [Room(Lab2, 60, 54), Room(Lab3, 60, 54)]);

        Assert.Equal([58, 60], plan.Rooms.Select(r => r.StudentCount));
        Assert.Equal(Index(59), plan.Rooms[1].FirstIndex);
    }

    [Fact]
    public void A_room_with_no_students_is_left_out()
    {
        var plan = ExamSeating.Seat(Batch(30), [Room(Lab2, 60), Room(Lab3, 60)]);

        Assert.Equal([Lab2], plan.Rooms.Select(r => r.HallId));
    }

    [Fact]
    public void Index_numbers_are_compared_in_upper_case_without_spaces()
    {
        var plan = ExamSeating.Seat(
            [new ExamStudent("b", "B", " 244002b "), new ExamStudent("a", "A", "244001A")],
            [Room(Lab2, 60)]);

        Assert.Equal(("244001A", "244002B"), (plan.Rooms[0].FirstIndex, plan.Rooms[0].LastIndex));
    }

    [Fact]
    public void Too_many_students_for_the_rooms_is_refused()
    {
        Assert.Throws<InvalidOperationException>(() => ExamSeating.Seat(Batch(121), [Room(Lab2, 60), Room(Lab3, 60)]));
    }
}
