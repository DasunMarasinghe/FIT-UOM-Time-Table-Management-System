using System.Text;
using Timetable.Application.Calendar;

namespace Timetable.UnitTests.Calendar;

public class IcsWriterTests
{
    private static readonly DateTimeOffset Start = new(2027, 1, 11, 2, 45, 0, TimeSpan.Zero);

    private static IcsEvent Event(string description = "Lecture", bool cancelled = false, DateTimeOffset? changed = null) =>
        new("abc@uom-fit-timetable", Start, Start.AddHours(2), "IN2101 lecture", "Hall 01", description, cancelled, changed);

    private static string Write(IcsEvent e) => IcsWriter.Write("Timetable", [e], Start);

    [Fact]
    public void An_event_has_a_stable_id_utc_times_and_a_status()
    {
        var text = Write(Event());

        Assert.StartsWith("BEGIN:VCALENDAR\r\n", text);
        Assert.EndsWith("END:VCALENDAR\r\n", text);
        Assert.Contains("UID:abc@uom-fit-timetable\r\n", text);
        Assert.Contains("DTSTART:20270111T024500Z\r\n", text);
        Assert.Contains("DTEND:20270111T044500Z\r\n", text);
        Assert.Contains("STATUS:CONFIRMED\r\n", text);
        Assert.DoesNotContain("SEQUENCE", text);
    }

    [Fact]
    public void A_later_change_has_a_higher_sequence_number()
    {
        static long Sequence(string text) =>
            long.Parse(text.Split("\r\n").Single(l => l.StartsWith("SEQUENCE:"))["SEQUENCE:".Length..]);

        var first = Write(Event(cancelled: true, changed: Start));
        Assert.Contains("STATUS:CANCELLED\r\n", first);
        Assert.True(Sequence(Write(Event(changed: Start.AddHours(1)))) > Sequence(first));
    }

    [Fact]
    public void Text_is_escaped_and_long_lines_are_folded_without_breaking_characters()
    {
        var description = "Room A, B; see \\ notes\nසිංහල " + new string('x', 200);

        var text = Write(Event(description));

        Assert.All(text.Split("\r\n"), line => Assert.True(Encoding.UTF8.GetByteCount(line) <= 75, line));
        var unfolded = text.Replace("\r\n ", "");
        Assert.Contains("DESCRIPTION:Room A\\, B\\; see \\\\ notes\\nසිංහල " + new string('x', 200), unfolded);
    }
}
