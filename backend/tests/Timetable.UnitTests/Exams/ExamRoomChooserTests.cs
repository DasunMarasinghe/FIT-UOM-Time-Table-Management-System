using Timetable.Application.Exams;

namespace Timetable.UnitTests.Exams;

public class ExamRoomChooserTests
{
    private static readonly Guid Annex = Guid.NewGuid();
    private static readonly Guid Main = Guid.NewGuid();

    private static ExamRoomCandidate Room(string name, int capacity, Guid? building = null) =>
        new(Guid.NewGuid(), name, building ?? Annex, "Building", capacity);

    private static List<string> Names(ExamRoomChoice? choice) =>
        choice!.Rooms.Select(r => r.Name).ToList();

    [Fact]
    public void The_worked_example_takes_two_large_labs_and_the_smallest_lab_that_seats_the_rest()
    {
        var choice = ExamRoomChooser.Choose(
            [Room("LAB2", 60), Room("LAB3", 60), Room("LAB4", 60), Room("AI LAB", 40)], 150);

        Assert.Equal(["LAB2", "LAB3", "AI LAB"], Names(choice));
        Assert.Equal(160, choice!.TotalSeats);
        Assert.Equal(10, choice.SpareSeats);
    }

    [Fact]
    public void One_room_that_fits_beats_two_smaller_rooms()
    {
        var choice = ExamRoomChooser.Choose([Room("LAB2", 60), Room("LAB3", 60), Room("LAB1", 120)], 110);

        Assert.Equal(["LAB1"], Names(choice));
    }

    [Fact]
    public void The_smallest_single_room_that_fits_is_chosen()
    {
        var choice = ExamRoomChooser.Choose([Room("Big", 200), Room("Medium", 120), Room("Small", 60)], 100);

        Assert.Equal(["Medium"], Names(choice));
    }

    [Fact]
    public void Rooms_in_one_building_beat_fewer_empty_seats_across_buildings()
    {
        var choice = ExamRoomChooser.Choose(
            [Room("A1", 60, Main), Room("A2", 60, Main), Room("B1", 41, Annex)], 100);

        Assert.Equal(["A1", "A2"], Names(choice));
        Assert.True(choice!.OneBuilding);
    }

    [Fact]
    public void The_seat_margin_is_kept_empty_in_every_room()
    {
        // 60 seats less 10% leaves 54, so 110 students need three rooms, not two.
        var choice = ExamRoomChooser.Choose(
            [Room("LAB2", 60), Room("LAB3", 60), Room("LAB4", 60)], 110, marginPercent: 10);

        Assert.Equal(3, choice!.Rooms.Count);
        Assert.All(choice.Rooms, r => Assert.Equal(54, r.UsableSeats));
    }

    [Fact]
    public void No_choice_when_all_the_rooms_together_are_too_small()
    {
        Assert.Null(ExamRoomChooser.Choose([Room("LAB2", 60), Room("LAB3", 60)], 121));
        Assert.Null(ExamRoomChooser.Choose([], 1));
    }

    [Fact]
    public void Capacity_is_never_exceeded()
    {
        var rooms = Enumerable.Range(1, 8).Select(i => Room($"R{i}", 30 + 10 * i)).ToList();

        foreach (var students in new[] { 1, 45, 99, 150, 260, 400 })
        {
            var choice = ExamRoomChooser.Choose(rooms, students);

            Assert.NotNull(choice);
            Assert.True(choice.TotalSeats >= students);
            Assert.Equal(choice.Rooms.Count, choice.Rooms.Select(r => r.HallId).Distinct().Count());
        }
    }
}
