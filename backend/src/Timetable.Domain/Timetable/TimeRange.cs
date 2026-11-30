namespace Timetable.Domain.Timetable;

/// <summary>A span of time that includes its start and excludes its end.</summary>
public readonly record struct TimeRange
{
    public TimeRange(DateTimeOffset start, DateTimeOffset end)
    {
        if (end <= start)
        {
            throw new ArgumentException("A class must end after it starts.", nameof(end));
        }

        Start = start;
        End = end;
    }

    public DateTimeOffset Start { get; }

    public DateTimeOffset End { get; }

    public TimeSpan Duration => End - Start;

    /// <summary>Ranges that only touch (one ends when the other starts) do not overlap.</summary>
    public bool Overlaps(TimeRange other) => Start < other.End && other.Start < End;
}
