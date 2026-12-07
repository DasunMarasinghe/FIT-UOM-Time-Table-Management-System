using System.Globalization;
using System.Numerics;
using CsvHelper;
using CsvHelper.Configuration;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Contracts.Academic;
using Timetable.Api.Data;
using Timetable.Api.Domain.Academic;

namespace Timetable.Api.Services.Academic;

/// <summary>400 errors of the CSV import (the file itself is unusable).</summary>
public sealed class ImportException(string code, string title, string detail)
    : ApiException(StatusCodes.Status400BadRequest, code, title, detail);

/// <summary>
/// CSV bulk import with row-level validation (Member 2). Loads a whole year of subjects, batches
/// or lecturers at once.
/// <list type="number">
/// <item>The file must be a CSV of at most 2 MB with the required header columns.</item>
/// <item>Every row is parsed and checked with the same FluentValidation validators the API uses,
///   plus lookups (does the department exist?) and duplicate checks within the file and against
///   the database.</item>
/// <item>CHECK mode only returns the report; IMPORT mode saves all valid rows in one transaction.</item>
/// </list>
/// Columns:
/// <list type="bullet">
/// <item>subjects: code, name, department_code, credits, weekly_hours</item>
/// <item>batches: name, programme_code, intake_year, size</item>
/// <item>lecturers: full_name, email, department_code, title, max_weekly_hours (email may be empty)</item>
/// </list>
/// </summary>
public sealed class ImportService(ApplicationDbContext db, IServiceProvider services)
{
    public const long MaxFileBytes = 2 * 1024 * 1024;

    public static readonly IReadOnlyDictionary<string, string[]> Columns = new Dictionary<string, string[]>
    {
        ["subjects"] = ["code", "name", "department_code", "credits", "weekly_hours"],
        ["batches"] = ["name", "programme_code", "intake_year", "size"],
        ["lecturers"] = ["full_name", "email", "department_code", "title", "max_weekly_hours"],
    };

    public async Task<ImportReport> ImportAsync(string kind, IFormFile? file, string mode, CancellationToken ct)
    {
        kind = kind.ToLowerInvariant();
        if (!Columns.TryGetValue(kind, out var required))
            throw new ImportException("UNKNOWN_IMPORT", "Unknown import",
                $"Cannot import '{kind}'. Use subjects, batches or lecturers.");

        var commit = mode.ToLowerInvariant() switch
        {
            "check" => false,
            "import" => true,
            _ => throw new ImportException("INVALID_MODE", "Invalid mode", "Mode must be 'check' or 'import'.")
        };

        if (file is null || file.Length == 0)
            throw new ImportException("EMPTY_FILE", "No file", "Upload a CSV file in the 'file' form field.");
        if (file.Length > MaxFileBytes)
            throw new ImportException("FILE_TOO_LARGE", "File too large", "The CSV file must be 2 MB or smaller.");

        var rows = await ReadRowsAsync(file, required, ct);

        var outcome = kind switch
        {
            "subjects" => await PrepareSubjectsAsync(rows, ct),
            "batches" => await PrepareBatchesAsync(rows, ct),
            _ => await PrepareLecturersAsync(rows, ct),
        };

        if (commit && outcome.Valid.Count > 0)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            db.AddRange(outcome.Valid);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        var failedRows = outcome.Errors.Select(e => e.Row).Distinct().Count();
        return new ImportReport(
            kind, commit ? "IMPORT" : "CHECK", rows.Count, outcome.Valid.Count, failedRows,
            outcome.Errors.OrderBy(e => e.Row).ToList());
    }

    // ---------- reading ----------

    private sealed record CsvRow(int Row, IReadOnlyDictionary<string, string> Fields)
    {
        public string Get(string column) => Fields.TryGetValue(column, out var v) ? v : string.Empty;
    }

    private static async Task<List<CsvRow>> ReadRowsAsync(IFormFile file, string[] required, CancellationToken ct)
    {
        var config = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            PrepareHeaderForMatch = a => a.Header.Trim().ToLowerInvariant(),
            TrimOptions = TrimOptions.Trim,
            MissingFieldFound = null,
            BadDataFound = null,
            IgnoreBlankLines = true,
        };

        using var reader = new StreamReader(file.OpenReadStream());
        using var csv = new CsvReader(reader, config);

        if (!await csv.ReadAsync() || !csv.ReadHeader() || csv.HeaderRecord is null)
            throw new ImportException("EMPTY_FILE", "Empty file", "The CSV file has no header row.");

        var header = csv.HeaderRecord.Select(h => h.Trim().ToLowerInvariant()).ToArray();
        var missing = required.Where(c => !header.Contains(c)).ToList();
        if (missing.Count > 0)
            throw new ImportException("MISSING_COLUMNS", "Missing columns",
                $"The CSV is missing these columns: {string.Join(", ", missing)}. Required: {string.Join(", ", required)}.");

        var rows = new List<CsvRow>();
        while (await csv.ReadAsync())
        {
            ct.ThrowIfCancellationRequested();
            var fields = required.ToDictionary(c => c, c => csv.GetField(c)?.Trim() ?? string.Empty);
            if (fields.Values.All(string.IsNullOrEmpty)) continue;
            rows.Add(new CsvRow(csv.Parser.Row, fields));
        }

        return rows;
    }

    // ---------- per kind ----------

    private sealed record Prepared(List<object> Valid, List<ImportRowError> Errors);

    private async Task<Prepared> PrepareSubjectsAsync(List<CsvRow> rows, CancellationToken ct)
    {
        var departments = await DepartmentCodesAsync(ct);
        var existing = (await db.Subjects.AsNoTracking().Select(s => s.Code).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return await PrepareAsync(rows, ct,
            columnFor: new()
            {
                ["Code"] = "code", ["Name"] = "name", ["DepartmentId"] = "department_code",
                ["Credits"] = "credits", ["WeeklyHours"] = "weekly_hours",
            },
            parse: (row, errors) =>
            {
                var departmentId = Lookup(departments, row, "department_code", "department", errors);
                var credits = Number<decimal>(row, "credits", errors);
                var hours = Number<int>(row, "weekly_hours", errors);
                return new SubjectRequest(row.Get("code").ToUpperInvariant(), row.Get("name"),
                    departmentId ?? Guid.Empty, credits ?? 0, hours ?? 0);
            },
            key: r => r.Code.ToUpperInvariant(),
            existsInDatabase: (r, _) => existing.Contains(r.Code),
            duplicateColumn: "code",
            duplicateLabel: r => $"Subject {r.Code}",
            toEntity: r => new Subject
            {
                Code = r.Code, Name = r.Name.Trim(), DepartmentId = r.DepartmentId,
                Credits = r.Credits, WeeklyHours = r.WeeklyHours,
            });
    }

    private async Task<Prepared> PrepareBatchesAsync(List<CsvRow> rows, CancellationToken ct)
    {
        var programmes = (await db.DegreeProgrammes.AsNoTracking().Select(p => new { p.Code, p.Id }).ToListAsync(ct))
            .ToDictionary(p => p.Code, p => p.Id, StringComparer.OrdinalIgnoreCase);
        var existing = (await db.Batches.AsNoTracking().Select(b => new { b.DegreeProgrammeId, b.IntakeYear }).ToListAsync(ct))
            .Select(b => $"{b.DegreeProgrammeId}:{b.IntakeYear}")
            .ToHashSet();

        return await PrepareAsync(rows, ct,
            columnFor: new()
            {
                ["Name"] = "name", ["DegreeProgrammeId"] = "programme_code",
                ["IntakeYear"] = "intake_year", ["Size"] = "size",
            },
            parse: (row, errors) =>
            {
                var programmeId = Lookup(programmes, row, "programme_code", "degree programme", errors);
                var year = Number<int>(row, "intake_year", errors);
                var size = Number<int>(row, "size", errors);
                return new BatchRequest(row.Get("name"), programmeId ?? Guid.Empty, year ?? 0, size ?? 0);
            },
            key: r => $"{r.DegreeProgrammeId}:{r.IntakeYear}",
            existsInDatabase: (r, k) => existing.Contains(k),
            duplicateColumn: "intake_year",
            duplicateLabel: r => $"A {r.IntakeYear} batch of this programme",
            toEntity: r => new Batch
            {
                Name = r.Name.Trim(), DegreeProgrammeId = r.DegreeProgrammeId, IntakeYear = r.IntakeYear, Size = r.Size,
            });
    }

    private async Task<Prepared> PrepareLecturersAsync(List<CsvRow> rows, CancellationToken ct)
    {
        var departments = await DepartmentCodesAsync(ct);
        var existing = (await db.Lecturers.AsNoTracking().Where(l => l.Email != null).Select(l => l.Email!).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return await PrepareAsync(rows, ct,
            columnFor: new()
            {
                ["FullName"] = "full_name", ["Email"] = "email", ["DepartmentId"] = "department_code",
                ["Title"] = "title", ["MaxWeeklyHours"] = "max_weekly_hours",
            },
            parse: (row, errors) =>
            {
                var departmentId = Lookup(departments, row, "department_code", "department", errors);
                var hours = Number<int>(row, "max_weekly_hours", errors);
                var email = row.Get("email");
                return new LecturerRequest(row.Get("full_name"), email.Length == 0 ? null : email.ToLowerInvariant(),
                    null, departmentId ?? Guid.Empty, row.Get("title"), hours ?? 0);
            },
            // Lecturers without an email cannot be matched, so they are never treated as duplicates.
            key: r => r.Email ?? $"row:{Guid.NewGuid()}",
            existsInDatabase: (r, _) => r.Email is not null && existing.Contains(r.Email),
            duplicateColumn: "email",
            duplicateLabel: r => $"Lecturer {r.Email}",
            toEntity: r => new Lecturer
            {
                FullName = r.FullName.Trim(), Email = r.Email, DepartmentId = r.DepartmentId,
                Title = r.Title.Trim(), MaxWeeklyHours = r.MaxWeeklyHours,
            });
    }

    // ---------- shared row pipeline ----------

    private async Task<Prepared> PrepareAsync<TRequest>(
        List<CsvRow> rows,
        CancellationToken ct,
        Dictionary<string, string> columnFor,
        Func<CsvRow, List<ImportRowError>, TRequest> parse,
        Func<TRequest, string> key,
        Func<TRequest, string, bool> existsInDatabase,
        string duplicateColumn,
        Func<TRequest, string> duplicateLabel,
        Func<TRequest, object> toEntity)
    {
        var validator = services.GetRequiredService<IValidator<TRequest>>();
        var valid = new List<object>();
        var errors = new List<ImportRowError>();
        var seen = new Dictionary<string, int>();

        foreach (var row in rows)
        {
            var rowErrors = new List<ImportRowError>();
            var request = parse(row, rowErrors);

            var result = await validator.ValidateAsync(request, ct);
            foreach (var failure in result.Errors)
            {
                var column = columnFor.GetValueOrDefault(failure.PropertyName);
                // A column that already failed to parse or look up is reported once.
                if (column is not null && rowErrors.Any(e => e.Column == column)) continue;
                rowErrors.Add(new ImportRowError(row.Row, column, failure.ErrorMessage));
            }

            if (rowErrors.Count == 0)
            {
                var k = key(request);
                if (seen.TryGetValue(k, out var firstRow))
                    rowErrors.Add(new ImportRowError(row.Row, duplicateColumn,
                        $"{duplicateLabel(request)} appears twice in the file (first on row {firstRow})."));
                else if (existsInDatabase(request, k))
                    rowErrors.Add(new ImportRowError(row.Row, duplicateColumn,
                        $"{duplicateLabel(request)} already exists."));
                else
                    seen[k] = row.Row;
            }

            if (rowErrors.Count == 0) valid.Add(toEntity(request));
            else errors.AddRange(rowErrors);
        }

        return new Prepared(valid, errors);
    }

    private async Task<Dictionary<string, Guid>> DepartmentCodesAsync(CancellationToken ct) =>
        (await db.Departments.AsNoTracking().Select(d => new { d.Code, d.Id }).ToListAsync(ct))
        .ToDictionary(d => d.Code, d => d.Id, StringComparer.OrdinalIgnoreCase);

    private static Guid? Lookup(Dictionary<string, Guid> codes, CsvRow row, string column, string what, List<ImportRowError> errors)
    {
        var code = row.Get(column);
        if (codes.TryGetValue(code, out var id)) return id;

        errors.Add(new ImportRowError(row.Row, column,
            code.Length == 0 ? $"The {what} code is required." : $"Unknown {what} '{code}'."));
        return null;
    }

    private static T? Number<T>(CsvRow row, string column, List<ImportRowError> errors) where T : struct, INumber<T>
    {
        var text = row.Get(column);
        if (T.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var value)) return value;

        errors.Add(new ImportRowError(row.Row, column,
            text.Length == 0 ? $"{column} is required." : $"'{text}' is not a valid number."));
        return null;
    }
}
