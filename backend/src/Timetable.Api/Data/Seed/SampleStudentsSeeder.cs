using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Data.Seed;

/// <summary>
/// Made-up index numbers in the university's format: two-digit intake year, four-digit running
/// number and a capital letter, e.g. 244087I. The first digit of the running number stands for
/// the programme (IT 4, ITM 5, AI 6), so programmes of one intake never share a number, and
/// the letter cycles A–Z so the numbers look real. Not the faculty's real check letters.
/// </summary>
public static class SampleIndexNumbers
{
    private static readonly IReadOnlyDictionary<string, int> ProgrammeDigits =
        new Dictionary<string, int> { ["IT"] = 4, ["ITM"] = 5, ["AI"] = 6 };

    /// <summary>The development student's place in IT 2024: in the middle, so their exam room is not the first.</summary>
    public const int DevStudentNumber = 87;

    public static bool HasProgramme(string programmeCode) => ProgrammeDigits.ContainsKey(programmeCode);

    /// <param name="number">1 to 999: the student's place in the batch.</param>
    public static string For(string programmeCode, int intakeYear, int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(number, 999);

        return $"{intakeYear % 100:00}{ProgrammeDigits[programmeCode]}{number:000}{(char)('A' + (number - 1) % 26)}";
    }
}

/// <summary>
/// Development only (Member 2, for the CA exam planner): fills every seeded batch with sample
/// students up to its size, each with an index number, so an exam for a whole batch needs
/// several rooms. They are named "Student 001" with emails like student001.it24@student.example
/// and have no password, so they cannot sign in; only the development student signs in, and
/// gets index number <see cref="SampleIndexNumbers.DevStudentNumber"/> of IT 2024.
///
/// Ids come from <see cref="SeedIds"/>, so running it again adds only what is missing, and a
/// development database seeded before this existed gets the students on its next start.
/// </summary>
public sealed class SampleStudentsSeeder(
    ApplicationDbContext db,
    IConfiguration configuration,
    ILogger<SampleStudentsSeeder> logger)
{
    public async Task SeedAsync(CancellationToken ct = default)
    {
        var batches = await db.Batches.AsNoTracking()
            .Select(b => new { b.Id, b.IntakeYear, b.Size, b.DegreeProgramme.Code })
            .ToListAsync(ct);

        // Only the batches the academic seed made: their ids are known.
        batches = batches
            .Where(b => SampleIndexNumbers.HasProgramme(b.Code) && b.Id == SeedIds.For($"batch:{b.Code}:{b.IntakeYear}"))
            .ToList();

        var studentRole = await db.Roles.Where(r => r.Name == Roles.Student).Select(r => r.Id).SingleOrDefaultAsync(ct);
        if (batches.Count == 0 || studentRole is null)
        {
            return;
        }

        var devStudent = await DevStudentAsync(ct);
        var existing = (await db.Users.Select(u => u.Id).ToListAsync(ct)).ToHashSet();
        var added = 0;

        foreach (var batch in batches)
        {
            var isDevBatch = batch.Id == DbSeeder.DevStudentBatchId && devStudent is not null;

            for (var n = 1; n <= Math.Min(batch.Size, 999); n++)
            {
                if (isDevBatch && n == SampleIndexNumbers.DevStudentNumber)
                {
                    continue; // the development student's seat
                }

                var id = SeedIds.For($"student:{batch.Code}:{batch.IntakeYear}:{n}").ToString();
                if (existing.Contains(id))
                {
                    continue;
                }

                var email = $"student{n:000}.{batch.Code.ToLowerInvariant()}{batch.IntakeYear % 100:00}@student.example";
                db.Users.Add(new ApplicationUser
                {
                    Id = id,
                    UserName = email,
                    NormalizedUserName = email.ToUpperInvariant(),
                    Email = email,
                    NormalizedEmail = email.ToUpperInvariant(),
                    EmailConfirmed = true,
                    FullName = $"Student {n:000}",
                    BatchId = batch.Id,
                    IndexNumber = SampleIndexNumbers.For(batch.Code, batch.IntakeYear, n),
                    // No password: these accounts cannot sign in.
                    SecurityStamp = Guid.NewGuid().ToString("N"),
                    ConcurrencyStamp = Guid.NewGuid().ToString(),
                });
                db.UserRoles.Add(new IdentityUserRole<string> { UserId = id, RoleId = studentRole });
                added++;
            }
        }

        // Only if a sample student does not already have that number (the development student
        // was added after the sample students).
        var devIndex = SampleIndexNumbers.For("IT", 2024, SampleIndexNumbers.DevStudentNumber);
        if (devStudent is { IndexNumber: null, BatchId: { } devBatch } && devBatch == DbSeeder.DevStudentBatchId &&
            !await db.Users.AnyAsync(u => u.IndexNumber == devIndex, ct))
        {
            devStudent.IndexNumber = devIndex;
        }

        await db.SaveChangesAsync(ct);

        if (added > 0)
        {
            logger.LogInformation("Added {Count} sample students with index numbers to {Batches} batches.", added, batches.Count);
        }
    }

    private async Task<ApplicationUser?> DevStudentAsync(CancellationToken ct)
    {
        var email = configuration["Seed:StudentEmail"];
        return string.IsNullOrWhiteSpace(email)
            ? null
            : await db.Users.SingleOrDefaultAsync(u => u.NormalizedEmail == email.ToUpperInvariant(), ct);
    }
}
