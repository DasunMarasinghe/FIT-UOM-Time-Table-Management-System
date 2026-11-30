namespace Timetable.Application.Timetable.Clashes;

/// <summary>
/// Shared by every module: call it before saving a class time or hall.
/// </summary>
public interface IClashService
{
    Task<ClashResult> CheckAsync(
        ClashCheckRequest request,
        CancellationToken cancellationToken = default);
}
