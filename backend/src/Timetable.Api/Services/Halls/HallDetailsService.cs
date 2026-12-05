using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Contracts.Halls;
using Timetable.Api.Data;
using Timetable.Api.Domain.Halls;

namespace Timetable.Api.Services.Halls;

/// <summary>
/// The equipment and opening hours of one hall: /halls/{hallId}/equipment and /halls/{hallId}/availability.
/// Lists are short, so they are not paged.
/// </summary>
// TODO(Member 1): a hall manager may only change halls in their own building (CanManageHall).
public class HallDetailsService(ApplicationDbContext db)
{
    // ---------- Equipment in a hall ----------

    private static readonly Expression<Func<HallEquipment, HallEquipmentDto>> EquipmentDto =
        e => new HallEquipmentDto(e.Id, e.HallId, e.EquipmentId, e.Equipment.Name, e.Quantity, e.Condition,
            e.CreatedAt, e.UpdatedAt);

    public async Task<IReadOnlyList<HallEquipmentDto>> ListEquipmentAsync(Guid hallId, CancellationToken ct)
    {
        await EnsureHallAsync(hallId, ct);
        return await db.HallEquipment.AsNoTracking().Where(e => e.HallId == hallId)
            .OrderBy(e => e.Equipment.Name).Select(EquipmentDto).ToListAsync(ct);
    }

    public async Task<HallEquipmentDto> GetEquipmentAsync(Guid hallId, Guid id, CancellationToken ct) =>
        await db.HallEquipment.AsNoTracking().Where(e => e.HallId == hallId && e.Id == id)
            .Select(EquipmentDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Hall equipment", id);

    public async Task<HallEquipmentDto> AddEquipmentAsync(Guid hallId, HallEquipmentRequest request, CancellationToken ct)
    {
        await EnsureHallAsync(hallId, ct);
        var entity = new HallEquipment { HallId = hallId };
        Apply(entity, request);
        db.HallEquipment.Add(entity);
        await db.SaveChangesAsync(ct);
        return await GetEquipmentAsync(hallId, entity.Id, ct);
    }

    public async Task<HallEquipmentDto> UpdateEquipmentAsync(
        Guid hallId, Guid id, HallEquipmentRequest request, CancellationToken ct)
    {
        var entity = await db.HallEquipment.FirstOrDefaultAsync(e => e.HallId == hallId && e.Id == id, ct)
                     ?? throw new NotFoundException("Hall equipment", id);
        Apply(entity, request);
        await db.SaveChangesAsync(ct);
        return await GetEquipmentAsync(hallId, id, ct);
    }

    public async Task RemoveEquipmentAsync(Guid hallId, Guid id, CancellationToken ct)
    {
        var entity = await db.HallEquipment.FirstOrDefaultAsync(e => e.HallId == hallId && e.Id == id, ct)
                     ?? throw new NotFoundException("Hall equipment", id);
        db.HallEquipment.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    private static void Apply(HallEquipment entity, HallEquipmentRequest request)
    {
        entity.EquipmentId = request.EquipmentId;
        entity.Quantity = request.Quantity;
        entity.Condition = request.Condition;
    }

    // ---------- Opening hours of a hall ----------

    private static readonly Expression<Func<HallAvailability, HallAvailabilityDto>> AvailabilityDto =
        a => new HallAvailabilityDto(a.Id, a.HallId, a.DayOfWeek, a.StartTime, a.EndTime, a.Available,
            a.EffectiveFrom, a.EffectiveTo, a.CreatedAt, a.UpdatedAt);

    public async Task<IReadOnlyList<HallAvailabilityDto>> ListAvailabilityAsync(Guid hallId, CancellationToken ct)
    {
        await EnsureHallAsync(hallId, ct);
        var windows = await db.HallAvailability.AsNoTracking().Where(a => a.HallId == hallId)
            .OrderBy(a => a.StartTime).Select(AvailabilityDto).ToListAsync(ct);

        // Monday first, Sunday last.
        return windows.OrderBy(a => ((int)a.DayOfWeek + 6) % 7).ThenBy(a => a.StartTime).ToList();
    }

    public async Task<HallAvailabilityDto> GetAvailabilityAsync(Guid hallId, Guid id, CancellationToken ct) =>
        await db.HallAvailability.AsNoTracking().Where(a => a.HallId == hallId && a.Id == id)
            .Select(AvailabilityDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Opening-hours window", id);

    public async Task<HallAvailabilityDto> AddAvailabilityAsync(
        Guid hallId, HallAvailabilityRequest request, CancellationToken ct)
    {
        await EnsureHallAsync(hallId, ct);
        await ThrowIfWindowOverlapsAsync(hallId, request, exceptId: null, ct);

        var entity = new HallAvailability { HallId = hallId };
        Apply(entity, request);
        db.HallAvailability.Add(entity);
        await db.SaveChangesAsync(ct);
        return await GetAvailabilityAsync(hallId, entity.Id, ct);
    }

    public async Task<HallAvailabilityDto> UpdateAvailabilityAsync(
        Guid hallId, Guid id, HallAvailabilityRequest request, CancellationToken ct)
    {
        var entity = await db.HallAvailability.FirstOrDefaultAsync(a => a.HallId == hallId && a.Id == id, ct)
                     ?? throw new NotFoundException("Opening-hours window", id);
        await ThrowIfWindowOverlapsAsync(hallId, request, exceptId: id, ct);

        Apply(entity, request);
        await db.SaveChangesAsync(ct);
        return await GetAvailabilityAsync(hallId, id, ct);
    }

    public async Task RemoveAvailabilityAsync(Guid hallId, Guid id, CancellationToken ct)
    {
        var entity = await db.HallAvailability.FirstOrDefaultAsync(a => a.HallId == hallId && a.Id == id, ct)
                     ?? throw new NotFoundException("Opening-hours window", id);
        db.HallAvailability.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Two windows of one hall may not cover the same time on the same day while both are in effect.
    /// Touching windows (08:00–12:00 and 12:00–18:00) are fine. Null effective dates mean no limit.
    /// </summary>
    private async Task ThrowIfWindowOverlapsAsync(
        Guid hallId, HallAvailabilityRequest r, Guid? exceptId, CancellationToken ct)
    {
        var clash = await db.HallAvailability.AsNoTracking()
            .Where(a => a.HallId == hallId && a.Id != exceptId && a.DayOfWeek == r.DayOfWeek)
            .Where(a => a.StartTime < r.EndTime && r.StartTime < a.EndTime)
            .Where(a => (a.EffectiveFrom == null || r.EffectiveTo == null || a.EffectiveFrom <= r.EffectiveTo) &&
                        (r.EffectiveFrom == null || a.EffectiveTo == null || r.EffectiveFrom <= a.EffectiveTo))
            .Select(a => new { a.StartTime, a.EndTime })
            .FirstOrDefaultAsync(ct);

        if (clash is not null)
        {
            throw new OverlapException(
                $"This hall already has a {r.DayOfWeek} window {clash.StartTime:HH\\:mm}–{clash.EndTime:HH\\:mm} " +
                "that overlaps. Change or remove it first.");
        }
    }

    private static void Apply(HallAvailability entity, HallAvailabilityRequest request)
    {
        entity.DayOfWeek = request.DayOfWeek;
        entity.StartTime = request.StartTime;
        entity.EndTime = request.EndTime;
        entity.Available = request.Available;
        entity.EffectiveFrom = request.EffectiveFrom;
        entity.EffectiveTo = request.EffectiveTo;
    }

    private async Task EnsureHallAsync(Guid hallId, CancellationToken ct)
    {
        if (!await db.Halls.AnyAsync(h => h.Id == hallId, ct)) throw new NotFoundException("Hall", hallId);
    }
}
