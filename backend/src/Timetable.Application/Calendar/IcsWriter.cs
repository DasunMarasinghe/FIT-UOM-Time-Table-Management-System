using System.Globalization;
using System.Text;

namespace Timetable.Application.Calendar;

/// <param name="Uid">Stays the same for the life of a class, so calendar apps update it in place.</param>
/// <param name="ChangedAt">When the class was last cancelled or moved; null if it never was.</param>
public sealed record IcsEvent(
    string Uid,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string Summary,
    string Location,
    string Description,
    bool Cancelled,
    DateTimeOffset? ChangedAt = null);

/// <summary>
/// Writes an iCalendar file (RFC 5545) that Google Calendar, Outlook and phones can subscribe
/// to. Times are written in UTC, so no time zone definition is needed.
/// </summary>
public static class IcsWriter
{
    private const int LineLimit = 75; // octets

    private static readonly DateTimeOffset SequenceEpoch = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static string Write(string calendarName, IEnumerable<IcsEvent> events, DateTimeOffset now)
    {
        var text = new StringBuilder();
        Line(text, "BEGIN:VCALENDAR");
        Line(text, "VERSION:2.0");
        Line(text, "PRODID:-//UOM FIT//Timetable//EN");
        Line(text, "CALSCALE:GREGORIAN");
        Line(text, "METHOD:PUBLISH");
        Line(text, "X-WR-CALNAME:" + Escape(calendarName));

        foreach (var e in events)
        {
            Line(text, "BEGIN:VEVENT");
            Line(text, "UID:" + e.Uid);
            Line(text, "DTSTAMP:" + Utc(now));
            Line(text, "DTSTART:" + Utc(e.StartsAt));
            Line(text, "DTEND:" + Utc(e.EndsAt));
            Line(text, "SUMMARY:" + Escape(e.Summary));
            Line(text, "LOCATION:" + Escape(e.Location));
            Line(text, "DESCRIPTION:" + Escape(e.Description));
            Line(text, e.Cancelled ? "STATUS:CANCELLED" : "STATUS:CONFIRMED");
            if (e.ChangedAt is { } changed)
            {
                // A later change gives a bigger number, which tells apps to replace their copy.
                var sequence = Math.Max(1, (long)(changed - SequenceEpoch).TotalMinutes);
                Line(text, "SEQUENCE:" + sequence.ToString(CultureInfo.InvariantCulture));
                Line(text, "LAST-MODIFIED:" + Utc(changed));
            }

            Line(text, "END:VEVENT");
        }

        Line(text, "END:VCALENDAR");
        return text.ToString();
    }

    private static string Utc(DateTimeOffset time) =>
        time.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

    private static string Escape(string value) =>
        value.Replace("\\", "\\\\")
            .Replace(";", "\\;")
            .Replace(",", "\\,")
            .Replace("\r\n", "\\n")
            .Replace("\n", "\\n")
            .Replace("\r", "\\n");

    /// <summary>Long lines continue on the next line after a space, without splitting a character.</summary>
    private static void Line(StringBuilder text, string line)
    {
        var octets = 0;
        foreach (var rune in line.EnumerateRunes())
        {
            if (octets + rune.Utf8SequenceLength > LineLimit)
            {
                text.Append("\r\n ");
                octets = 1;
            }

            text.Append(rune.ToString());
            octets += rune.Utf8SequenceLength;
        }

        text.Append("\r\n");
    }
}
