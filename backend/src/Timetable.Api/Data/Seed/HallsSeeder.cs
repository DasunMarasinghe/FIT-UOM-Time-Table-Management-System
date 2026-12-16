using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Domain.Halls;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Data;

namespace Timetable.Api.Data.Seed;

/// <summary>
/// Development seed data for the halls module (Member 4): buildings, halls, equipment, opening
/// hours, some lecturer availability, and allocations for the IT 2024 batch.
/// Runs after AcademicSeeder and before StudentTimetableSeeder, and does nothing if buildings already exist.
///
/// Hall ids come from SeedIds ("hall:L1", "hall:LAB1", ...), the same keys StudentTimetableSeeder
/// uses, so the sample timetable points at these halls.
///
/// The development hall manager account (DbSeeder, "Seed:HallManagerEmail") is made the manager of
/// the two sample buildings, so the hall manager screens have halls to show.
/// TODO(Member 4): replace the placeholder buildings and halls with the real FIT hall list.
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

    public async Task SeedAsync(CancellationToken ct = default)
    {
        if (await db.Buildings.IgnoreQueryFilters().AnyAsync(ct))
        {
            logger.LogInformation("Halls seed skipped: data already present.");
            await LinkDevHallManagerAsync(ct);
            return;
        }

        // ---------- Buildings ----------
        var main = Building("main", "FIT Main Building", "Faculty of Information Technology, Katubedda");
        var annex = Building("annex", "FIT Annex", "Faculty of Information Technology, Katubedda");

        // ---------- Halls (keys L1, L2, L3 and LAB1 are used by the sample timetable) ----------
        var halls = new[]
        {
            Hall("L1", "Lecture Hall 01", main, 120, HallType.LectureHall),
            Hall("L2", "Lecture Hall 02", main, 150, HallType.LectureHall),
            Hall("L3", "Lecture Hall 03", main, 120, HallType.LectureHall),
            Hall("L4", "Main Auditorium", main, 250, HallType.LectureHall),
            Hall("L5", "Seminar Room 01", annex, 60, HallType.LectureHall),
            Hall("L6", "Seminar Room 02", annex, 40, HallType.LectureHall),
            Hall("LAB1", "Computer Lab 01", annex, 120, HallType.ComputerLab),
            Hall("LAB2", "Computer Lab 02", annex, 60, HallType.ComputerLab),
        };

        // ---------- Equipment ----------
        var projector = Equipment("Projector");
        var smartBoard = Equipment("Smart board");
        var sound = Equipment("Sound system");
        var aircon = Equipment("Air conditioning");
        var computers = Equipment("Computers");

        var hallEquipment = new List<HallEquipment>();
        foreach (var hall in halls)
        {
            hallEquipment.Add(Has(hall, projector, 1));
            hallEquipment.Add(Has(hall, aircon, hall.Capacity >= 120 ? 4 : 2));
            if (hall.Capacity >= 120) hallEquipment.Add(Has(hall, sound, 1));
            if (hall.HallType == HallType.ComputerLab) hallEquipment.Add(Has(hall, computers, hall.Capacity));
        }
        hallEquipment.Add(Has(halls[0], smartBoard, 1));
        // One projector out of order, to show that only WORKING equipment counts.
        hallEquipment.Single(e => e.HallId == halls[5].Id && e.EquipmentId == projector.Id)
            .Condition = EquipmentCondition.OutOfOrder;

        // ---------- Opening hours: weekdays 08:00–18:00 ----------
        var weekdays = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday };
        var openingHours = (
            from hall in halls
            from day in weekdays
            select new HallAvailability
            {
                Id = SeedIds.For($"hall-availability:{hall.Id}:{day}"),
                HallId = hall.Id,
                DayOfWeek = day,
                StartTime = new TimeOnly(8, 0),
                EndTime = new TimeOnly(18, 0),
                Available = true,
            }).ToList();

        db.Buildings.AddRange(main, annex);
        db.Halls.AddRange(halls);
        db.Equipment.AddRange(projector, smartBoard, sound, aircon, computers);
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
            "Halls seed added 2 buildings, {Halls} halls, 5 equipment types, {Windows} opening-hours windows, " +
            "{Unavailable} lecturer availability windows and {Allocations} allocations.",
            halls.Length, openingHours.Count, lecturerAvailability.Count, allocations.Count);

        await LinkDevHallManagerAsync(ct);

        // ----- local helpers -----
        static Building Building(string key, string name, string location) =>
            new() { Id = SeedIds.For($"building:{key}"), Name = name, Location = location };

        static Hall Hall(string key, string name, Building building, int capacity, HallType type) =>
            new() { Id = SeedIds.For($"hall:{key}"), Name = name, BuildingId = building.Id, Capacity = capacity, HallType = type };

        static Equipment Equipment(string name) => new() { Id = SeedIds.For($"equipment:{name}"), Name = name };

        static HallEquipment Has(Hall hall, Equipment equipment, int quantity) =>
            new()
            {
                Id = SeedIds.For($"hall-equipment:{hall.Id}:{equipment.Name}"),
                HallId = hall.Id, EquipmentId = equipment.Id, Quantity = quantity,
            };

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
