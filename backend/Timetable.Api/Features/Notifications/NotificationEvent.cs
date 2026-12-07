namespace Timetable.Api.Features.Notifications;

public enum NotificationKind
{
    ClassChanged,
    RequestSubmitted,
    RequestApproved,
    RequestRejected,
    RequestNeedsNewTime
}

/// <summary>
/// Something that happened and that people may need to hear about.
/// Fill in only the ids that apply to the kind of event.
/// </summary>
public record NotificationEvent
{
    public required NotificationKind Kind { get; init; }
    public required string Title { get; init; }
    public required string Body { get; init; }
    public string? Link { get; init; }

    /// <summary>The user who caused the event. They are never notified.</summary>
    public string? ActorId { get; init; }

    public Guid? BatchId { get; init; }
    public string? LecturerId { get; init; }
    public Guid? OldHallId { get; init; }
    public Guid? NewHallId { get; init; }
    public string? RequesterId { get; init; }

    /// <summary>Approvers of the current step, used by RequestSubmitted.</summary>
    public IReadOnlyCollection<string> ApproverIds { get; init; } = [];
}
