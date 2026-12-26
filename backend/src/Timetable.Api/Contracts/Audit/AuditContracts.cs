using Timetable.Api.Common.Paging;
using Timetable.Api.Domain.Audit;

namespace Timetable.Api.Contracts.Audit;

/// <summary>One changed field. From is null for a new value, To is null for a cleared one.</summary>
public sealed record AuditChange(string Field, string? From, string? To);

public sealed record AuditEntryDto(
    Guid Id,
    DateTimeOffset OccurredAt,
    string ActorName,
    AuditAction Action,
    string EntityType,
    string EntityName,
    IReadOnlyList<AuditChange> Changes);

/// <summary>Search matches the person's or the record's name.</summary>
public sealed class AuditQuery : PageQuery
{
    /// <summary>e.g. "HALL".</summary>
    public string? EntityType { get; set; }

    public AuditAction? Action { get; set; }

    /// <summary>First Sri Lanka date, inclusive.</summary>
    public DateOnly? From { get; set; }

    /// <summary>Last Sri Lanka date, inclusive.</summary>
    public DateOnly? To { get; set; }
}
