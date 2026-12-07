namespace Timetable.Api.Contracts.Academic;

// ---------- Teaching weeks: GET /semesters/{id}/teaching-weeks ----------

/// <param name="Parity">"ODD" or "EVEN", for ODD_WEEKS / EVEN_WEEKS sessions.</param>
/// <param name="TeachingDays">The days of this week on which regular classes can happen.</param>
public record TeachingWeekDto(int Number, DateOnly StartsOn, DateOnly EndsOn, string Parity, IReadOnlyList<DateOnly> TeachingDays);

// ---------- Semester rollover: POST /semesters/{id}/rollover ----------

/// <summary>Copy the semester in the URL (the source) into <paramref name="TargetSemesterId"/>.</summary>
/// <param name="TargetSemesterId">A DRAFT semester with no offerings yet.</param>
public record RolloverRequest(Guid TargetSemesterId);

/// <param name="YearShift">
/// How many years batches move on: 1 from 2026/2027 to 2027/2028, so the 2025 batch takes what the 2024 batch had.
/// </param>
/// <param name="Skipped">Things not copied, with the reason.</param>
/// <param name="Clashes">Sessions copied without classes because they no longer fit; fix them before activating.</param>
public record RolloverReport(
    Guid SourceSemesterId,
    Guid TargetSemesterId,
    int YearShift,
    int OfferingsCopied,
    int AllocationsCopied,
    int SessionsCopied,
    int ClassesCreated,
    IReadOnlyList<RolloverSkip> Skipped,
    IReadOnlyList<RolloverClash> Clashes);

/// <param name="Kind">OFFERING, ALLOCATION or SESSION.</param>
public record RolloverSkip(string Kind, string Item, string Reason);

/// <param name="SessionId">The copied session in the target semester (it has no classes yet).</param>
public record RolloverClash(Guid SessionId, string Item, IReadOnlyList<string> Problems);

// ---------- CSV import: POST /imports/{kind}?mode=check|import ----------

/// <param name="Kind">subjects, batches or lecturers.</param>
/// <param name="Mode">CHECK (nothing saved) or IMPORT (valid rows saved in one transaction).</param>
/// <param name="Imported">Rows saved; in CHECK mode, rows that would be saved.</param>
public record ImportReport(
    string Kind,
    string Mode,
    int TotalRows,
    int Imported,
    int Failed,
    IReadOnlyList<ImportRowError> Errors);

/// <param name="Row">The line in the file: the header is row 1, so the first data row is 2.</param>
/// <param name="Column">The CSV column, or null for a problem with the whole row.</param>
public record ImportRowError(int Row, string? Column, string Message);
