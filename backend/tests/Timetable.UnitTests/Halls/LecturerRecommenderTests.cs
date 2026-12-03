using Timetable.Application.Halls;
using Timetable.Application.Halls.Recommendations;

namespace Timetable.UnitTests.Halls;

public class LecturerRecommenderTests
{
    private static readonly Guid It = Guid.NewGuid();
    private static readonly Guid Maths = Guid.NewGuid();
    private static readonly SubjectToTeach Subject = new("IN2101", It, 4);

    private static LecturerCandidate Lecturer(
        string name, Guid? department = null, int past = 0, int current = 0, int max = 16,
        params AvailabilityWindow[] availability) =>
        new(Guid.NewGuid(), name, department ?? It, department == Maths ? "CM" : "IT",
            past, current, max, availability);

    private static AvailabilityWindow Window(DayOfWeek day, string start, string end, bool available) =>
        new(day, TimeOnly.Parse(start), TimeOnly.Parse(end), available);

    private static LecturerSuggestion One(LecturerCandidate candidate) =>
        Assert.Single(LecturerRecommender.Rank(Subject, [candidate]));

    [Fact]
    public void The_only_lecturer_from_the_right_department_ranks_first()
    {
        var ranked = LecturerRecommender.Rank(Subject,
        [
            Lecturer("A Outsider", Maths),
            Lecturer("Z Insider"),
        ]);

        Assert.Equal("Z Insider", ranked[0].Lecturer.Name);
        Assert.Equal(30, ranked[0].DepartmentPoints);
        Assert.Equal(0, ranked[1].DepartmentPoints);
    }

    [Fact]
    public void A_lecturer_at_their_limit_is_listed_last_with_a_warning()
    {
        // Best on every other count, but already full.
        var full = Lecturer("Full", past: 5, current: 10, max: 12);
        var ranked = LecturerRecommender.Rank(Subject, [full, Lecturer("Other", Maths)]);

        Assert.Equal("Other", ranked[0].Lecturer.Name);
        Assert.Null(ranked[0].Warning);
        Assert.True(ranked[1].OverLimit);
        Assert.Equal("Would have 14 hours a week; the limit is 12.", ranked[1].Warning);
    }

    [Fact]
    public void Reaching_the_limit_exactly_is_allowed()
    {
        var suggestion = One(Lecturer("Exact", current: 8, max: 12));

        Assert.False(suggestion.OverLimit);
        Assert.Equal(20, suggestion.CapacityPoints);
    }

    [Theory]
    [InlineData(0, 0, "new to IN2101")]
    [InlineData(1, 8, "taught IN2101 once")]
    [InlineData(2, 17, "taught IN2101 twice")]
    [InlineData(3, 25, "taught IN2101 3 times")]
    [InlineData(7, 25, "taught IN2101 7 times")]
    public void Experience_earns_more_for_each_past_semester(int past, int points, string reason)
    {
        var suggestion = One(Lecturer("L", past: past));

        Assert.Equal(points, suggestion.ExperiencePoints);
        Assert.Contains(reason, suggestion.Reason);
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(12, 20)]  // 4 h free, 4 needed
    [InlineData(14, 10)]  // 2 h free
    [InlineData(16, 0)]
    [InlineData(20, 0)]   // already over
    public void Spare_capacity_is_compared_with_the_subjects_hours(int current, int points) =>
        Assert.Equal(points, One(Lecturer("L", current: current, max: 16)).CapacityPoints);

    [Fact]
    public void A_perfect_candidate_scores_100_with_a_one_line_reason()
    {
        var suggestion = One(Lecturer("Perfect", past: 3, current: 6, max: 12));

        Assert.Equal(100, suggestion.Score);
        Assert.Equal("same department, taught IN2101 3 times, 6 h free", suggestion.Reason);
    }

    [Fact]
    public void A_whole_week_leaves_out_lunch_and_the_union_hour()
    {
        // 4.25 h before lunch and 6.25 h after, five days, less 2 h on Thursday morning.
        Assert.Equal(TimeSpan.FromHours(10.5 * 5 - 2), LecturerRecommender.AvailableTeachingTime([]));
    }

    [Fact]
    public void Listing_available_times_limits_the_lecturer_to_them()
    {
        var suggestion = One(Lecturer("Visitor",
            availability: Window(DayOfWeek.Friday, "13:15", "15:15", true)));

        Assert.Equal(13, suggestion.AvailabilityPoints); // 2 of 4 h: 12.5 rounds up
        Assert.Contains("available for only 2 of 4 h", suggestion.Reason);
    }

    [Fact]
    public void Touching_windows_join_and_short_gaps_do_not_count()
    {
        var time = LecturerRecommender.AvailableTeachingTime(
        [
            Window(DayOfWeek.Monday, "13:15", "14:00", true),
            Window(DayOfWeek.Monday, "14:00", "15:00", true),   // joins to 1.75 h
            Window(DayOfWeek.Tuesday, "08:15", "09:00", true),  // under an hour
        ]);

        Assert.Equal(TimeSpan.FromHours(1.75), time);
    }

    [Fact]
    public void Unavailable_times_are_taken_out()
    {
        var time = LecturerRecommender.AvailableTeachingTime(
        [
            Window(DayOfWeek.Monday, "08:00", "18:00", true),
            Window(DayOfWeek.Monday, "09:00", "17:00", false),
        ]);

        // 08:15-09:00 is too short; 17:00-18:00 counts.
        Assert.Equal(TimeSpan.FromHours(1), time);
    }

    [Fact]
    public void A_lecturer_away_all_week_earns_no_availability_points()
    {
        var away = Enumerable.Range(1, 5)
            .Select(d => Window((DayOfWeek)d, "08:00", "20:00", false)).ToArray();

        Assert.Equal(0, One(Lecturer("Away", availability: away)).AvailabilityPoints);
    }

    [Fact]
    public void Equal_scores_are_ordered_by_free_hours_then_name()
    {
        var ranked = LecturerRecommender.Rank(Subject,
        [
            Lecturer("Bimal", max: 10),
            Lecturer("Amal", max: 10),
            Lecturer("Chamari", max: 14),
        ]);

        Assert.Equal(["Chamari", "Amal", "Bimal"], ranked.Select(r => r.Lecturer.Name));
    }
}
