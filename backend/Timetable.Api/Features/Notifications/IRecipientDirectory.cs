namespace Timetable.Api.Features.Notifications;

public enum NotificationCategory
{
    TimetableChanges,
    RequestDecisions,
    ClassReminders
}

public record NotificationPreferences(
    bool TimetableChanges = true,
    bool RequestDecisions = true,
    bool ClassReminders = true,
    bool EmailEnabled = true)
{
    public bool Allows(NotificationCategory category) => category switch
    {
        NotificationCategory.TimetableChanges => TimetableChanges,
        NotificationCategory.RequestDecisions => RequestDecisions,
        NotificationCategory.ClassReminders => ClassReminders,
        _ => throw new ArgumentOutOfRangeException(nameof(category))
    };
}

/// <summary>
/// Looks up people owned by other modules (users, batches, halls).
/// To be implemented with Members 1, 2 and 4.
/// </summary>
public interface IRecipientDirectory
{
    /// <summary>Students and representatives of the batch.</summary>
    Task<IReadOnlyCollection<string>> GetBatchMemberIdsAsync(
        Guid batchId, CancellationToken cancellationToken = default);

    Task<string?> GetHallManagerIdAsync(
        Guid hallId, CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<string>> GetCoordinatorIdsAsync(
        CancellationToken cancellationToken = default);

    /// <summary>Users without saved preferences may be left out of the result.</summary>
    Task<IReadOnlyDictionary<string, NotificationPreferences>> GetPreferencesAsync(
        IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default);
}
