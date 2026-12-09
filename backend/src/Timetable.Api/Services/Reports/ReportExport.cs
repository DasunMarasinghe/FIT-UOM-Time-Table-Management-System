using System.Globalization;
using System.Text;
using CsvHelper;
using CsvHelper.Configuration;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Timetable.Api.Contracts.Halls;
using Timetable.Api.Contracts.Reports;

namespace Timetable.Api.Services.Reports;

/// <summary>A report as plain rows, ready to be written as a spreadsheet or a printed page.</summary>
public sealed record ReportTable(
    string Title, string Subtitle, IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string>> Rows);

public static class ReportExport
{
    public static ReportTable Utilisation(UtilisationReportDto report) => new(
        "Hall utilisation",
        Subtitle(report.Period),
        ["Hall", "Building", "Week starting", "Open hours", "Booked hours", "Used %"],
        report.Halls.SelectMany(hall => hall.Weeks.Select(week => Row(
                hall.HallName, hall.BuildingName, Date(week.WeekStart),
                Number(week.OpenHours), Number(week.BookedHours), week.UsedPercent?.ToString() ?? "")))
            .ToList());

    public static ReportTable Changes(ChangeReportDto report) => new(
        "Timetable changes",
        $"{Subtitle(report.Period)} · {report.Totals.Cancellations} cancelled, "
        + $"{report.Totals.Reschedules} rescheduled, {report.Totals.Relocations} relocated",
        ["Date", "Time", "Subject", "Batch", "Lecturer", "Change", "Reason", "Hall", "New date", "New time",
            "New hall", "Changed by"],
        report.Changes.Select(c => Row(
                Date(c.Date), $"{Time(c.StartTime)}-{Time(c.EndTime)}", c.SubjectCode, c.BatchName, c.LecturerName,
                c.Type.ToString(), c.Reason, c.HallName,
                c.NewDate is { } d ? Date(d) : "",
                c.NewStartTime is { } s && c.NewEndTime is { } e ? $"{Time(s)}-{Time(e)}" : "",
                c.NewHallName ?? "", c.ChangedBy))
            .ToList());

    public static ReportTable Workload(ReportPeriodDto period, IReadOnlyList<LecturerWorkloadDto> lecturers) => new(
        "Lecturer workload",
        period.SemesterName,
        ["Lecturer", "Department", "Weekly limit", "Planned hours", "Average week", "Busiest week hours",
            "Busiest week", "Load %", "Status"],
        lecturers.Select(l => Row(
                l.LecturerName, l.DepartmentCode, l.MaxWeeklyHours.ToString(), l.PlannedWeeklyHours.ToString(),
                Number(l.AverageWeekHours), Number(l.BusiestWeekHours),
                l.BusiestWeek is { } week ? Date(week) : "", l.LoadPercent.ToString(), l.Status.ToString()))
            .ToList());

    /// <summary>UTF-8 with a byte order mark, so Excel reads it correctly.</summary>
    public static byte[] ToCsv(ReportTable table)
    {
        var config = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            // Reasons are typed by users: never let one run as a spreadsheet formula.
            InjectionOptions = InjectionOptions.Escape,
        };

        using var stream = new MemoryStream();
        using (var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)))
        using (var csv = new CsvWriter(writer, config))
        {
            foreach (var row in table.Rows.Prepend(table.Headers))
            {
                foreach (var cell in row)
                {
                    csv.WriteField(cell);
                }

                csv.NextRecord();
            }
        }

        return stream.ToArray();
    }

    /// <summary>A landscape A4 table with the header repeated on every page.</summary>
    public static byte[] ToPdf(ReportTable table) => Document.Create(document => document.Page(page =>
    {
        page.Size(PageSizes.A4.Landscape());
        page.Margin(28);
        page.DefaultTextStyle(text => text.FontSize(9));

        page.Header().PaddingBottom(10).Column(column =>
        {
            column.Item().Text(table.Title).FontSize(16).Bold();
            column.Item().Text($"Faculty of Information Technology · {table.Subtitle}").FontColor(Colors.Grey.Darken2);
        });

        if (table.Rows.Count == 0)
        {
            page.Content().Text("Nothing to report for this period.");
        }
        else
        {
            page.Content().Table(grid =>
            {
                grid.ColumnsDefinition(columns =>
                {
                    foreach (var _ in table.Headers)
                    {
                        columns.RelativeColumn();
                    }
                });

                grid.Header(header =>
                {
                    foreach (var title in table.Headers)
                    {
                        header.Cell().Background(Colors.Grey.Lighten3).Padding(3).Text(title).Bold();
                    }
                });

                foreach (var cell in table.Rows.SelectMany(row => row))
                {
                    grid.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).Text(cell);
                }
            });
        }

        page.Footer().AlignRight().Text(text =>
        {
            text.CurrentPageNumber();
            text.Span(" / ");
            text.TotalPages();
        });
    })).GeneratePdf();

    private static IReadOnlyList<string> Row(params string[] cells) => cells;

    private static string Subtitle(ReportPeriodDto period) =>
        $"{period.SemesterName} · {Date(period.From)} to {Date(period.To)}";

    private static string Date(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Time(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    private static string Number(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
