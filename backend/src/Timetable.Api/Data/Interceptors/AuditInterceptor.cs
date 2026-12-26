using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Timetable.Api.Contracts.Audit;
using Timetable.Api.Data.Configurations.Audit;
using Timetable.Api.Data.Conventions;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Audit;
using Timetable.Api.Domain.Changes;
using Timetable.Api.Domain.Exams;
using Timetable.Api.Domain.Halls;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Domain.Requests;
using Timetable.Domain.Timetable;
using OccurrenceRow = Timetable.Api.Domain.Timetable.Occurrence;
using SessionRow = Timetable.Api.Domain.Timetable.Session;

namespace Timetable.Api.Data.Interceptors;

/// <summary>
/// Records who created, changed or deleted a record (Member 1). The entry is added to the same
/// save, so a change and its entry are stored together or not at all. Only changes made by a
/// signed-in person are recorded; seeding and background work are not.
///
/// Register it before TimestampSoftDeleteInterceptor, which turns deletes into updates.
/// Generated rows (dated classes, exam rooms) and personal ones (notifications) are left out:
/// the session, exam or class change that made them is recorded instead.
/// </summary>
public sealed class AuditInterceptor(IHttpContextAccessor http, TimeProvider clock) : SaveChangesInterceptor
{
    private const int ValueLength = 200;

    /// <summary>The recorded tables and the name each has in the log.</summary>
    private static readonly IReadOnlyDictionary<Type, string> Audited = new Dictionary<Type, string>
    {
        [typeof(ApplicationUser)] = "USER_ACCOUNT",
        [typeof(IdentityUserRole<string>)] = "USER_ROLE",
        [typeof(Department)] = "DEPARTMENT",
        [typeof(DegreeProgramme)] = "DEGREE_PROGRAMME",
        [typeof(Batch)] = "BATCH",
        [typeof(Subject)] = "SUBJECT",
        [typeof(Semester)] = "SEMESTER",
        [typeof(AcademicCalendarEvent)] = "CALENDAR_EVENT",
        [typeof(Lecturer)] = "LECTURER",
        [typeof(Offering)] = "OFFERING",
        [typeof(Building)] = "BUILDING",
        [typeof(Hall)] = "HALL",
        [typeof(Equipment)] = "EQUIPMENT",
        [typeof(HallEquipment)] = "HALL_EQUIPMENT",
        [typeof(HallAvailability)] = "HALL_AVAILABILITY",
        [typeof(HallMaintenance)] = "HALL_MAINTENANCE",
        [typeof(LecturerAvailability)] = "LECTURER_AVAILABILITY",
        [typeof(Allocation)] = "ALLOCATION",
        [typeof(SessionRow)] = "SESSION",
        [typeof(SessionChange)] = "CLASS_CHANGE",
        [typeof(ClassRequest)] = "CLASS_REQUEST",
        [typeof(ExamBooking)] = "CA_EXAM",
    };

    /// <summary>Bookkeeping columns that say nothing about what the person did.</summary>
    private static readonly HashSet<string> Ignored =
    [
        "CreatedAt", "UpdatedAt", "DeletedAt",
        nameof(ApplicationUser.UserName), nameof(ApplicationUser.NormalizedUserName),
        nameof(ApplicationUser.NormalizedEmail), nameof(ApplicationUser.EmailConfirmed),
        nameof(ApplicationUser.SecurityStamp), nameof(ApplicationUser.ConcurrencyStamp),
        nameof(ApplicationUser.AccessFailedCount), nameof(ApplicationUser.LockoutEnabled),
        nameof(ApplicationUser.LockoutEnd), nameof(ApplicationUser.KeycloakId),
        nameof(ApplicationUser.PhoneNumberConfirmed), nameof(ApplicationUser.TwoFactorEnabled),
    ];

    /// <summary>Recorded as changed, but the value itself is never written to the log.</summary>
    private static readonly HashSet<string> Hidden =
        [nameof(ApplicationUser.PasswordHash), nameof(ApplicationUser.PhoneNumber)];

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        RecordAsync(eventData.Context, CancellationToken.None).GetAwaiter().GetResult();
        return base.SavingChanges(eventData, result);
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await RecordAsync(eventData.Context, cancellationToken);
        return await base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private async Task RecordAsync(DbContext? context, CancellationToken ct)
    {
        if (context is not ApplicationDbContext db ||
            http.HttpContext?.User is not { Identity.IsAuthenticated: true } person ||
            person.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId)
        {
            return;
        }

        var changed = db.ChangeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted &&
                        Audited.ContainsKey(e.Entity.GetType()))
            .ToList();

        var names = new RecordNames(db, ct);
        var entries = new List<AuditEntry>();
        foreach (var entry in changed)
        {
            var action = entry.State switch
            {
                EntityState.Added => AuditAction.Create,
                EntityState.Deleted => AuditAction.Delete,
                _ => AuditAction.Update,
            };

            var changes = action == AuditAction.Delete ? [] : await ChangesAsync(entry, names);
            if (action == AuditAction.Update && changes.Count == 0) continue;

            var key = entry.Properties.Where(p => p.Metadata.IsPrimaryKey()).Select(p => p.CurrentValue);
            entries.Add(new AuditEntry
            {
                OccurredAt = clock.GetUtcNow(),
                ActorUserId = actorId,
                ActorName = Shorten(person.FindFirstValue(ClaimTypes.Name) ?? actorId, AuditEntryConfiguration.ActorNameLength),
                Action = action,
                EntityType = Audited[entry.Entity.GetType()],
                EntityId = string.Join('/', key),
                EntityName = Shorten(await names.OfAsync(entry.Entity), AuditEntryConfiguration.EntityNameLength),
                Changes = JsonSerializer.Serialize(changes),
            });
        }

        db.AuditEntries.AddRange(entries);
    }

    private static async Task<List<AuditChange>> ChangesAsync(EntityEntry entry, RecordNames names)
    {
        var added = entry.State == EntityState.Added;
        var changes = new List<AuditChange>();
        foreach (var property in entry.Properties)
        {
            var name = property.Metadata.Name;
            if (property.Metadata.IsPrimaryKey() || property.Metadata.IsShadowProperty() || Ignored.Contains(name)) continue;

            var before = added ? null : property.OriginalValue;
            var after = property.CurrentValue;
            if (Equals(before, after) || (added && after is "")) continue;

            changes.Add(Hidden.Contains(name)
                ? new AuditChange(name, null, "(hidden)")
                : new AuditChange(name, await FormatAsync(property, before, names), await FormatAsync(property, after, names)));
        }

        return changes;
    }

    private static async Task<string?> FormatAsync(PropertyEntry property, object? value, RecordNames names)
    {
        if (value is null) return null;

        // A link to another record is shown by that record's name, not its id.
        var principal = property.Metadata.GetContainingForeignKeys()
            .FirstOrDefault(fk => fk.Properties.Count == 1)?.PrincipalEntityType.ClrType;
        if (principal is null && property.Metadata.Name == nameof(Building.ManagerId))
        {
            principal = typeof(ApplicationUser);
        }
        if (principal is not null)
        {
            return Shorten(await names.FindAsync(principal, value) ?? value.ToString()!, ValueLength);
        }

        return Shorten(value switch
        {
            bool yes => yes ? "Yes" : "No",
            Enum e => NameCase.ToSnakeCase(e.ToString()).ToUpperInvariant(),
            DateTimeOffset at => SriLankaTime.ToLocal(at).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            TimeOnly time => time.ToString("HH:mm", CultureInfo.InvariantCulture),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
        }, ValueLength);
    }

    private static string Shorten(string text, int length) => text.Length <= length ? text : text[..(length - 1)] + "…";

    /// <summary>Readable names of records. Records already loaded are not read from the database again.</summary>
    private sealed class RecordNames(ApplicationDbContext db, CancellationToken ct)
    {
        public async Task<string?> FindAsync(Type type, object id) =>
            await db.FindAsync(type, [id], ct) is { } entity ? await OfAsync(entity) : null;

        private async Task<string> NameAsync<T>(object id) => await FindAsync(typeof(T), id) ?? "deleted record";

        public async Task<string> OfAsync(object entity) => entity switch
        {
            ApplicationUser u => $"{u.FullName} ({u.Email})",
            IdentityUserRole<string> r => $"{await NameAsync<ApplicationUser>(r.UserId)}: {await NameAsync<IdentityRole>(r.RoleId)}",
            IdentityRole r => r.Name ?? r.Id,
            Department d => d.Name,
            DegreeProgramme p => p.Name,
            Batch b => b.Name,
            Subject s => $"{s.Code} {s.Name}",
            Semester s => $"{s.AcademicYear} Semester {s.Number}",
            AcademicCalendarEvent e => e.Name,
            Lecturer l => $"{l.Title} {l.FullName}".Trim(),
            Offering o => $"{await SubjectCodeAsync(o.SubjectId)} for {await NameAsync<Batch>(o.BatchId)}",
            Building b => b.Name,
            Hall h => h.Name,
            Equipment e => e.Name,
            HallEquipment e => $"{await NameAsync<Equipment>(e.EquipmentId)} in {await NameAsync<Hall>(e.HallId)}",
            HallAvailability a => $"{await NameAsync<Hall>(a.HallId)}, {a.DayOfWeek}",
            HallMaintenance m => await NameAsync<Hall>(m.HallId),
            LecturerAvailability a => $"{await NameAsync<Lecturer>(a.LecturerId)}, {a.DayOfWeek}",
            Allocation a => $"{await NameAsync<Lecturer>(a.LecturerId)}: {await NameAsync<Offering>(a.OfferingId)}",
            SessionRow s => $"{await NameAsync<Offering>(s.OfferingId)}, {s.DayOfWeek} {Time(s.StartTime)}",
            OccurrenceRow o => await NameAsync<SessionRow>(o.SessionId),
            SessionChange c => await NameAsync<OccurrenceRow>(c.OccurrenceId),
            ClassRequest r => $"{await NameAsync<Offering>(r.OfferingId)}, {Date(r.Date)} {Time(r.StartTime)}",
            ExamBooking e => $"CA exam, {await NameAsync<Offering>(e.OfferingId)}",
            _ => entity.GetType().Name,
        };

        private async Task<string> SubjectCodeAsync(Guid id) =>
            (await db.FindAsync<Subject>([id], ct))?.Code ?? "deleted subject";

        private static string Time(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

        private static string Date(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}
