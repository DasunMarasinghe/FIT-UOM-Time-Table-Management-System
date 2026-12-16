using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Domain.Halls;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Data;

namespace Timetable.Api.Data.Seed;

/// <summary>One room of the faculty's list.</summary>
/// <param name="Key">Fixed id key (SeedIds "hall:{Key}"). L1, L2, L3, LAB1 and LAB2 keep the keys of the
/// earlier placeholder halls, because the sample timetable points at them.</param>
/// <param name="InAnnex">Labs are in the annex, lecture halls in the main building.</param>
public sealed record HallSpec(string Key, string Name, HallType Type, int Capacity, bool InAnnex);

/// <summary>
/// Development seed data for the halls module (Member 4): the faculty's rooms, equipment, opening
/// hours, some lecturer availability, and allocations for the IT 2024 batch.
/// Runs after AcademicSeeder and before StudentTimetableSeeder.
///
/// The rooms are the faculty's own list ("Class Rooms &amp; Labs allocation"), see <see cref="FacultyHalls"/>.
/// A database that already has halls is brought up to date instead of being skipped:
/// untouched placeholder halls are renamed or removed and missing rooms are added (see
/// <see cref="EnsureFacultyHallsAsync"/>).
///
/// The development hall manager account (DbSeeder, "Seed:HallManagerEmail") is made the manager of
/// the two sample buildings, so the hall manager screens have halls to show.
/// </summary>
public sealed class HallsSeeder(
    ApplicationDbContext db,
    UserManager<ApplicationUser> users,
    IConfiguration configuration,
    ILogger<HallsSeeder> logger)
{
    private const string Semester1 = "2026/2027:1";
    private const string ItBatch2024 = "IT 2024 Batch";

    private static readonly Guid MainBuildingId = SeedIds.For("building:main");
    private static readonly Guid AnnexBuildingId = SeedIds.For("building:annex");

    /// <summary>
    /// The faculty's rooms, in the order of its allocation sheet: 13 lecture halls, then 19 labs.
    /// TODO(Member 4): only the names are the faculty's. The buildings, seats and equipment are
    /// placeholders until the real figures are known; change them here or in Halls &amp; Buildings.
    /// Codes read floor, type, number, wing: 1LH01A is the first lecture hall on floor 1, wing A.
    /// </summary>
    public static readonly IReadOnlyList<HallSpec> FacultyHalls =
    [
        // Lecture halls
        Lecture("L1", "1LH01A", 120),
        Lecture("L2", "1LH02A", 150),
        Lecture("L3", "2LH01A", 120),
        Lecture("3LH02A", "3LH02A"),
        Lecture("3LH01A", "3LH01A"),
        Lecture("4DL01", "4DL01", 60),
        Lecture("4LH01A", "4LH01A"),
        Lecture("4LH02A", "4LH02A"),
        Lecture("0LH02A", "0LH02A"),
        Lecture("0LH01A", "0LH01A"),
        Lecture("1LH03A", "1LH03A"),
        Lecture("2LH02A", "2LH02A"),
        Lecture("2LH03A", "2LH03A"),

        // Labs
        Lab("LAB1", "LAB1", 120),
        Lab("LAB2", "LAB2", 60),
        Lab("LAB3", "LAB3", 60),
        Lab("LAB4", "LAB4", 60),
        Lab("LAB5", "LAB5", 60),
        Lab("LAB6", "LAB6", 60),
        Lab("LAB7", "LAB 7", 60),
        Lab("LAB8", "LAB 8", 60),
        Lab("DE-LAB", "DE Lab (Hardware)", 40),
        Lab("ES-LAB", "ES Lab (Hardware)", 40),
        Lab("AI-LAB", "AI LAB", 40),
        Lab("LAB30B", "Lab 30B", 30),
        Lab("HPC-LAB", "HPC Lab", 30),
        Lab("ERP-LAB", "ERP System Lab", 40),
        Lab("EMBEDDED-LAB", "Electronic & Embedded System Lab", 40),
        Lab("BEHAVIORAL-LAB", "Behavioral Science Lab", 40),
        Lab("DATASCIENCE-LAB", "Data Science Lab", 40),
        Lab("MAC-LAB", "MAC Lab", 40),
        Lab("NETWORK-LAB", "Network Lab", 40),
    ];

    private static HallSpec Lecture(string key, string name, int capacity = 100) =>
        new(key, name, HallType.LectureHall, capacity, InAnnex: false);

    private static HallSpec Lab(string key, string name, int capacity) =>
        new(key, name, HallType.ComputerLab, capacity, InAnnex: true);

    /// <summary>The names the earlier placeholder halls had, by key.</summary>
    private static readonly IReadOnlyDictionary<string, string> PlaceholderNames = new Dictionary<string, string>
    {
        ["L1"] = "Lecture Hall 01",
        ["L2"] = "Lecture Hall 02",
        ["L3"] = "Lecture Hall 03",
        ["L4"] = "Main Auditorium",
        ["L5"] = "Seminar Room 01",
        ["L6"] = "Seminar Room 02",
        ["LAB1"] = "Computer Lab 01",
        ["LAB2"] = "Computer Lab 02",
    };

    private static readonly string[] EquipmentNames =
        ["Projector", "Smart board", "Sound system", "Air conditioning", "Computers"];

    private static readonly DayOfWeek[] Weekdays =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    // One hall has a smart board, and one a projector that is out of order, to show that only
    // equipment in working order counts.
    private static readonly Guid SmartBoardHallId = HallId("L1");
    private static readonly Guid BrokenProjectorHallId = HallId("1LH03A");

    private static Guid HallId(string key) => SeedIds.For($"hall:{key}");

    private static Guid EquipmentId(string name) => SeedIds.For($"equipment:{name}");

    public async Task SeedAsync(CancellationToken ct = default)
    {
        if (await db.Buildings.IgnoreQueryFilters().AnyAsync(ct))
        {
            logger.LogInformation("Halls seed: data already present, checking the faculty's room list.");
            await EnsureFacultyHallsAsync(ct);
            await LinkDevHallManagerAsync(ct);
            return;
        }

        // ---------- Buildings, halls, equipment and opening hours ----------
        var main = Building("main", "FIT Main Building", "Faculty of Information Technology, Katubedda");
        var annex = Building("annex", "FIT Annex", "Faculty of Information Technology, Katubedda");

        var halls = FacultyHalls.Select(NewHall).ToList();
        var hallEquipment = halls.SelectMany(EquipmentOf).ToList();
        var openingHours = halls.SelectMany(OpeningHoursOf).ToList();

        db.Buildings.AddRange(main, annex);
        db.Halls.AddRange(halls);
        db.Equipment.AddRange(EquipmentNames.Select(n => new Equipment { Id = EquipmentId(n), Name = n }));
        db.HallEquipment.AddRange(hallEquipment);
        db.HallAvailability.AddRange(openingHours);

        // ---------- Lecturer availability and allocations (only if the academic seed ran) ----------
        var lecturerAvailability = new List<LecturerAvailability>();
        var allocations = new List<Allocation>();

        if (await db.Lecturers.AnyAsync(l => l.Id == SeedIds.For("lecturer:Nadeesha Perera"), ct))
        {
            lecturerAvailability.AddRange(
            [
                Unavailable("Anura Jayawardena", DayOfWeek.Wednesday, 13, 17, "Faculty board meetings"),
                Unavailable("Dilini Herath", DayOfWeek.Friday, 8, 10, "Teaches at another faculty"),
                Unavailable("Sanduni Rathnayake", DayOfWeek.Tuesday, 8, 12, "Research day"),
            ]);

            // The IT 2024 batch's semester 1 subjects, matching the sample timetable.
            var plan = new (string Subject, string Lecturer, int Hours, AllocationRole Role)[]
            {
                ("IN2101", "Nadeesha Perera", 2, AllocationRole.Main),
                ("IN2101", "Ishara Fernando", 2, AllocationRole.Assistant),
                ("IN2111", "Kasun Wijesinghe", 4, AllocationRole.Main),
                ("IN2121", "Tharindu Silva", 3, AllocationRole.Main),
                ("CM2111", "Sanduni Rathnayake", 3, AllocationRole.Main),
                ("IS2101", "Dilini Herath", 2, AllocationRole.Main),
            };

            var offeringIds = plan.Select(p => OfferingId(p.Subject)).Distinct().ToList();
            var existing = await db.Offerings.Where(o => offeringIds.Contains(o.Id)).Select(o => o.Id).ToListAsync(ct);

            allocations.AddRange(plan
                .Where(p => existing.Contains(OfferingId(p.Subject)))
                .Select(p => new Allocation
                {
                    Id = SeedIds.For($"allocation:{Semester1}:{p.Subject}:{ItBatch2024}:{p.Lecturer}"),
                    OfferingId = OfferingId(p.Subject),
                    LecturerId = SeedIds.For($"lecturer:{p.Lecturer}"),
                    WeeklyHours = p.Hours,
                    Role = p.Role,
                }));

            db.LecturerAvailability.AddRange(lecturerAvailability);
            db.Allocations.AddRange(allocations);
        }

        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Halls seed added 2 buildings, {Halls} halls, {Types} equipment types, {Windows} opening-hours windows, " +
            "{Unavailable} lecturer availability windows and {Allocations} allocations.",
            halls.Count, EquipmentNames.Length, openingHours.Count, lecturerAvailability.Count, allocations.Count);

        await LinkDevHallManagerAsync(ct);

        // ----- local helpers -----
        static Building Building(string key, string name, string location) =>
            new() { Id = SeedIds.For($"building:{key}"), Name = name, Location = location };

        static LecturerAvailability Unavailable(string lecturer, DayOfWeek day, int fromHour, int toHour, string reason) =>
            new()
            {
                Id = SeedIds.For($"lecturer-availability:{lecturer}:{day}:{fromHour}"),
                LecturerId = SeedIds.For($"lecturer:{lecturer}"),
                DayOfWeek = day,
                StartTime = new TimeOnly(fromHour, 0),
                EndTime = new TimeOnly(toHour, 0),
                Available = false,
                Reason = reason,
            };

        static Guid OfferingId(string subject) => SeedIds.For($"offering:{Semester1}:{subject}:{ItBatch2024}");
    }

    // ---------- the faculty's rooms ----------

    private static Hall NewHall(HallSpec spec) => new()
    {
        Id = HallId(spec.Key),
        Name = spec.Name,
        BuildingId = spec.InAnnex ? AnnexBuildingId : MainBuildingId,
        Capacity = spec.Capacity,
        HallType = spec.Type,
    };

    private static IEnumerable<HallEquipment> EquipmentOf(Hall hall)
    {
        yield return Has(hall, "Projector", 1,
            hall.Id == BrokenProjectorHallId ? EquipmentCondition.OutOfOrder : EquipmentCondition.Working);
        yield return Has(hall, "Air conditioning", hall.Capacity >= 120 ? 4 : 2);

        if (hall.Capacity >= 120) yield return Has(hall, "Sound system", 1);
        if (hall.HallType == HallType.ComputerLab) yield return Has(hall, "Computers", hall.Capacity);
        if (hall.Id == SmartBoardHallId) yield return Has(hall, "Smart board", 1);
    }

    private static HallEquipment Has(
        Hall hall, string equipment, int quantity, EquipmentCondition condition = EquipmentCondition.Working) =>
        new()
        {
            Id = SeedIds.For($"hall-equipment:{hall.Id}:{equipment}"),
            HallId = hall.Id,
            EquipmentId = EquipmentId(equipment),
            Quantity = quantity,
            Condition = condition,
        };

    /// <summary>Weekdays 08:00–18:00.</summary>
    private static IEnumerable<HallAvailability> OpeningHoursOf(Hall hall) =>
        Weekdays.Select(day => new HallAvailability
        {
            Id = SeedIds.For($"hall-availability:{hall.Id}:{day}"),
            HallId = hall.Id,
            DayOfWeek = day,
            StartTime = new TimeOnly(8, 0),
            EndTime = new TimeOnly(18, 0),
            Available = true,
        });

    /// <summary>
    /// Brings a database that was seeded earlier up to date with <see cref="FacultyHalls"/>,
    /// without wiping it. Anything someone has changed is left alone:
    /// <list type="bullet">
    /// <item>a placeholder hall that still has its placeholder name is renamed (a hall someone
    /// renamed is kept);</item>
    /// <item>a placeholder hall that is not in the list is removed, if still untouched and never used;</item>
    /// <item>a room of the list that does not exist is added, with its equipment and opening hours
    /// (a room someone deleted is not brought back).</item>
    /// </list>
    /// </summary>
    private async Task EnsureFacultyHallsAsync(CancellationToken ct)
    {
        var listed = FacultyHalls.ToDictionary(s => s.Key);
        var ids = listed.Keys.Concat(PlaceholderNames.Keys).Select(HallId).ToList();
        var known = await db.Halls.IgnoreQueryFilters().Where(h => ids.Contains(h.Id)).ToDictionaryAsync(h => h.Id, ct);

        var renamed = 0;
        var removed = 0;
        var added = 0;

        foreach (var (key, placeholder) in PlaceholderNames)
        {
            if (!known.TryGetValue(HallId(key), out var hall) || hall.DeletedAt is not null || hall.Name != placeholder)
            {
                continue;
            }

            if (listed.TryGetValue(key, out var spec))
            {
                if (!await db.Halls.AnyAsync(h => h.Name == spec.Name, ct))
                {
                    hall.Name = spec.Name;
                    renamed++;
                }
            }
            else if (await IsUnusedAsync(hall.Id, ct))
            {
                db.HallEquipment.RemoveRange(await db.HallEquipment.Where(e => e.HallId == hall.Id).ToListAsync(ct));
                db.HallAvailability.RemoveRange(await db.HallAvailability.Where(a => a.HallId == hall.Id).ToListAsync(ct));
                db.Halls.Remove(hall);
                removed++;
            }
        }

        await db.SaveChangesAsync(ct);

        // Equipment types and buildings are only used if they are still there.
        var typeIds = (await db.Equipment.Select(e => e.Id).ToListAsync(ct)).ToHashSet();
        var buildingIds = (await db.Buildings.Select(b => b.Id).ToListAsync(ct)).ToHashSet();

        foreach (var spec in FacultyHalls.Where(s => !known.ContainsKey(HallId(s.Key))))
        {
            var hall = NewHall(spec);
            if (!buildingIds.Contains(hall.BuildingId) || await db.Halls.AnyAsync(h => h.Name == hall.Name, ct))
            {
                continue;
            }

            db.Halls.Add(hall);
            db.HallEquipment.AddRange(EquipmentOf(hall).Where(e => typeIds.Contains(e.EquipmentId)));
            db.HallAvailability.AddRange(OpeningHoursOf(hall));
            added++;
        }

        await db.SaveChangesAsync(ct);

        if (renamed + removed + added > 0)
        {
            logger.LogInformation(
                "The faculty's room list was applied: {Renamed} halls renamed, {Removed} placeholders removed, {Added} halls added.",
                renamed, removed, added);
        }
    }

    /// <summary>No class, class date or maintenance refers to the hall.</summary>
    private async Task<bool> IsUnusedAsync(Guid hallId, CancellationToken ct) =>
        !await db.Sessions.IgnoreQueryFilters().AnyAsync(s => s.HallId == hallId, ct) &&
        !await db.Occurrences.IgnoreQueryFilters().AnyAsync(o => o.HallId == hallId, ct) &&
        !await db.HallMaintenance.IgnoreQueryFilters().AnyAsync(m => m.HallId == hallId, ct);

    /// <summary>
    /// Makes the development hall manager the manager of each sample building that has none.
    /// A building someone has already assigned is left as it is.
    /// </summary>
    private async Task LinkDevHallManagerAsync(CancellationToken ct)
    {
        var email = configuration["Seed:HallManagerEmail"];
        if (string.IsNullOrWhiteSpace(email) || await users.FindByEmailAsync(email) is not { } manager)
        {
            return;
        }

        var unmanaged = await db.Buildings
            .Where(b => (b.Id == MainBuildingId || b.Id == AnnexBuildingId) && b.ManagerId == null)
            .ToListAsync(ct);

        if (unmanaged.Count == 0)
        {
            return;
        }

        foreach (var building in unmanaged)
        {
            building.ManagerId = manager.Id;
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("The development hall manager now manages {Count} sample building(s).", unmanaged.Count);
    }
}
