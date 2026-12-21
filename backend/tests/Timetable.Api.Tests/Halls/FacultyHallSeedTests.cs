using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Timetable.Api.Data.Seed;
using Timetable.Api.Domain.Halls;

namespace Timetable.Api.Tests.Halls;

/// <summary>The faculty's room list is seeded (HallsSeeder). Needs Docker Desktop running.</summary>
public class FacultyHallSeedTests(PostgresApiFactory factory) : IClassFixture<PostgresApiFactory>
{
    private static readonly Guid PhaseOne = SeedIds.For("building:main");
    private static readonly Guid PhaseTwo = SeedIds.For("building:annex");

    [Fact]
    public async Task The_faculty_rooms_are_seeded_with_their_types_and_equipment()
    {
        await factory.WithDbAsync(async db =>
        {
            var ids = HallsSeeder.FacultyHalls.Select(s => SeedIds.For($"hall:{s.Key}")).ToList();
            var halls = await db.Halls.Where(h => ids.Contains(h.Id)).ToListAsync();

            Assert.Equal(HallsSeeder.FacultyHalls.Count, halls.Count);
            Assert.Equal(halls.Count, halls.Select(h => h.Name).Distinct().Count());

            // Named and placed as on the faculty's floor directory board.
            var byName = halls.ToDictionary(h => h.Name);
            Assert.Equal(HallType.LectureHall, byName["1LH01A - Lecture Hall - 01"].HallType);
            Assert.Equal(PhaseOne, byName["1LH01A - Lecture Hall - 01"].BuildingId);
            Assert.Equal(HallType.LectureHall, byName["4LH02A - Auditorium - 02"].HallType);
            Assert.Equal(PhaseTwo, byName["4LH02A - Auditorium - 02"].BuildingId);
            Assert.Equal(HallType.ComputerLab, byName["Computer Laboratory - 09"].HallType);
            Assert.Equal(PhaseOne, byName["Computer Laboratory - 09"].BuildingId);
            Assert.Equal(PhaseTwo, byName["HPC Lab (High Performance Computer Laboratory)"].BuildingId);
            Assert.Equal(12, halls.Count(h => h.HallType == HallType.LectureHall));
            Assert.Equal(9, halls.Count(h => h.Name.StartsWith("Computer Laboratory - ")));

            // Rooms that are not on the board are not seeded.
            Assert.DoesNotContain(halls, h => h.Name is "4DL01" or "MAC Lab" or "Lab 30B" or "AI LAB" or "Network Lab");

            Assert.Equal("FIT Phase 1", (await db.Buildings.SingleAsync(b => b.Id == PhaseOne)).Name);
            Assert.Equal("FIT Phase 2", (await db.Buildings.SingleAsync(b => b.Id == PhaseTwo)).Name);

            // The sample timetable's halls keep their keys, so it now runs in real rooms.
            Assert.Equal("1LH01A - Lecture Hall - 01", (await db.Halls.SingleAsync(h => h.Id == SeedIds.For("hall:L1"))).Name);
            Assert.Equal("Computer Laboratory - 01", (await db.Halls.SingleAsync(h => h.Id == SeedIds.For("hall:LAB1"))).Name);

            // Every room has opening hours on the five weekdays, and a projector.
            var withHours = await db.HallAvailability.Where(a => ids.Contains(a.HallId))
                .GroupBy(a => a.HallId).Select(g => g.Count()).ToListAsync();
            Assert.All(withHours, n => Assert.Equal(5, n));
            Assert.Equal(ids.Count, withHours.Count);

            var projectors = await db.HallEquipment.Where(e => ids.Contains(e.HallId) && e.Equipment.Name == "Projector").ToListAsync();
            Assert.Equal(ids.Count, projectors.Count);

            // One projector is out of order, to show that only working equipment counts.
            var broken = Assert.Single(projectors, p => p.Condition == EquipmentCondition.OutOfOrder);
            Assert.Equal(SeedIds.For("hall:1LH03A"), broken.HallId);
        });
    }
}

/// <summary>
/// A database seeded with the earlier placeholder halls is brought up to date without being
/// wiped. Own database, because it changes halls.
/// </summary>
public class FacultyHallUpgradeTests(PostgresApiFactory factory) : IClassFixture<PostgresApiFactory>
{
    private static readonly Guid MainBuilding = SeedIds.For("building:main");
    private static readonly Guid Annex = SeedIds.For("building:annex");

    private async Task SeedAgainAsync()
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<HallsSeeder>().SeedAsync();
    }

    [Fact]
    public async Task An_earlier_database_gets_the_room_list_and_keeps_what_people_changed()
    {
        var l1 = SeedIds.For("hall:L1");
        var l2 = SeedIds.For("hall:L2");
        var l3 = SeedIds.For("hall:L3");
        var mac = SeedIds.For("hall:MAC-LAB");
        var ai = SeedIds.For("hall:AI-LAB");
        var l4 = SeedIds.For("hall:L4");
        var l5 = SeedIds.For("hall:L5");
        var lab5 = SeedIds.For("hall:LAB5");

        await factory.WithDbAsync(async db =>
        {
            // The database as the earlier seed left it: placeholder names, two placeholder halls
            // that are not in the list, and one room of the list missing.
            (await db.Halls.SingleAsync(h => h.Id == l1)).Name = "Lecture Hall 01";
            (await db.Halls.SingleAsync(h => h.Id == l2)).Name = "My Own Name"; // someone renamed it
            (await db.Buildings.SingleAsync(b => b.Id == MainBuilding)).Name = "FIT Main Building";

            // As the faculty's allocation sheet left it: a sheet name in the wrong building, and
            // two rooms that are not on the floor board, one of them used by a closure.
            var hall3 = await db.Halls.SingleAsync(h => h.Id == l3);
            hall3.Name = "2LH01A";
            hall3.BuildingId = Annex;
            db.Halls.Add(new Hall { Id = mac, Name = "MAC Lab", BuildingId = Annex, Capacity = 40, HallType = HallType.ComputerLab });
            db.Halls.Add(new Hall { Id = ai, Name = "AI LAB", BuildingId = Annex, Capacity = 40, HallType = HallType.ComputerLab });
            db.Halls.Add(new Hall { Id = l4, Name = "Main Auditorium", BuildingId = MainBuilding, Capacity = 250, HallType = HallType.LectureHall });
            db.Halls.Add(new Hall { Id = l5, Name = "Seminar Room 01", BuildingId = MainBuilding, Capacity = 60, HallType = HallType.LectureHall });
            await db.SaveChangesAsync();

            // Closures refer to Seminar Room 01 and the AI LAB, so they are in use and must stay.
            foreach (var used in new[] { l5, ai })
            {
                db.HallMaintenance.Add(new HallMaintenance
                {
                    HallId = used, StartsAt = new DateTimeOffset(2043, 1, 1, 0, 0, 0, TimeSpan.Zero),
                    EndsAt = new DateTimeOffset(2043, 1, 2, 0, 0, 0, TimeSpan.Zero), Reason = "Repairs",
                });
            }
            await db.SaveChangesAsync();

            await db.HallEquipment.IgnoreQueryFilters().Where(e => e.HallId == lab5).ExecuteDeleteAsync();
            await db.HallAvailability.IgnoreQueryFilters().Where(a => a.HallId == lab5).ExecuteDeleteAsync();
            await db.Halls.IgnoreQueryFilters().Where(h => h.Id == lab5).ExecuteDeleteAsync();
        });

        await SeedAgainAsync();

        await factory.WithDbAsync(async db =>
        {
            Assert.Equal("1LH01A - Lecture Hall - 01", (await db.Halls.SingleAsync(h => h.Id == l1)).Name);
            Assert.Equal("My Own Name", (await db.Halls.SingleAsync(h => h.Id == l2)).Name);
            Assert.Equal("FIT Phase 1", (await db.Buildings.SingleAsync(b => b.Id == MainBuilding)).Name);

            var hall3 = await db.Halls.SingleAsync(h => h.Id == l3);
            Assert.Equal("2LH01A - Lecture Hall - 03", hall3.Name);
            Assert.Equal(MainBuilding, hall3.BuildingId);

            Assert.False(await db.Halls.AnyAsync(h => h.Id == mac), "an unused room that is not on the board is removed");
            Assert.Equal("AI LAB", (await db.Halls.SingleAsync(h => h.Id == ai)).Name);
            Assert.False(await db.Halls.AnyAsync(h => h.Id == l4), "an untouched, unused placeholder is removed");
            Assert.Equal("Seminar Room 01", (await db.Halls.SingleAsync(h => h.Id == l5)).Name);

            var restored = await db.Halls.SingleAsync(h => h.Id == lab5);
            Assert.Equal("Computer Laboratory - 05", restored.Name);
            Assert.Equal(5, await db.HallAvailability.CountAsync(a => a.HallId == lab5));
            Assert.True(await db.HallEquipment.AnyAsync(e => e.HallId == lab5 && e.Equipment.Name == "Computers"));
        });

        // Running it again changes nothing.
        var before = await CountAsync();
        await SeedAgainAsync();
        Assert.Equal(before, await CountAsync());

        async Task<(int Halls, int Equipment, int Windows)> CountAsync()
        {
            (int, int, int) counts = default;
            await factory.WithDbAsync(async db => counts = (
                await db.Halls.IgnoreQueryFilters().CountAsync(),
                await db.HallEquipment.IgnoreQueryFilters().CountAsync(),
                await db.HallAvailability.IgnoreQueryFilters().CountAsync()));
            return counts;
        }
    }
}
