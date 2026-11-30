namespace Timetable.Api.Domain.Common;

/// <summary>
/// Base for every module table: UUID key, timestamps and soft delete.
/// Timestamps and DeletedAt are set by TimestampSoftDeleteInterceptor; never set them by hand.
/// </summary>
public abstract class BaseEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}
