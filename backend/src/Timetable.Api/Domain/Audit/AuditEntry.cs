namespace Timetable.Api.Domain.Audit;

public enum AuditAction
{
    Create,
    Update,
    Delete,
}

/// <summary>
/// One change a signed-in person made to a record (Member 1). Written by AuditInterceptor in the
/// same save as the change itself. Not a BaseEntity: entries are never edited or soft-deleted.
/// The names are copies, so an entry still reads well after the person or the record is gone.
/// </summary>
public class AuditEntry
{
    /// <summary>UUID v7, so ids sort by time.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public DateTimeOffset OccurredAt { get; set; }

    /// <summary>The ASP.NET Identity user id. No foreign key: the account may be deleted later.</summary>
    public string ActorUserId { get; set; } = string.Empty;

    public string ActorName { get; set; } = string.Empty;

    public AuditAction Action { get; set; }

    /// <summary>What kind of record, e.g. "HALL" or "USER_ACCOUNT" (see AuditInterceptor).</summary>
    public string EntityType { get; set; } = string.Empty;

    public string EntityId { get; set; } = string.Empty;

    /// <summary>A readable name, e.g. "IN2101 for IT 2024 Batch".</summary>
    public string EntityName { get; set; } = string.Empty;

    /// <summary>JSON list of { field, from, to }. Empty for a delete.</summary>
    public string Changes { get; set; } = "[]";
}
