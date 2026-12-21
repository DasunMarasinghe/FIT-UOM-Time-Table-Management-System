using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Timetable.Api.Data.Seed;
using Timetable.Api.Tests.Infrastructure;

namespace Timetable.Api.Tests.Exams;

/// <summary>Made-up index numbers: the format and the place of the development student.</summary>
public class SampleIndexNumbersTests
{
    [Theory]
    [InlineData("IT", 2024, 1, "244001A")]
    [InlineData("IT", 2024, 26, "244026Z")]
    [InlineData("IT", 2024, 27, "244027A")]
    [InlineData("IT", 2025, 1, "254001A")]
    [InlineData("ITM", 2024, 60, "245060H")]
    [InlineData("AI", 2022, 55, "226055C")]
    public void Index_numbers_have_the_university_format(string programme, int intake, int number, string expected)
    {
        Assert.Equal(expected, SampleIndexNumbers.For(programme, intake, number));
        Assert.Matches("^[0-9]{6}[A-Z]$", expected);
    }

    [Fact]
    public void The_development_student_sits_in_the_middle_of_IT_2024()
    {
        Assert.Equal("244087I", SampleIndexNumbers.For("IT", 2024, SampleIndexNumbers.DevStudentNumber));
    }
}

/// <summary>A database of its own with the development student switched on, as in Development.</summary>
public sealed class SampleStudentsSeedFactory : PostgresApiFactory
{
    public const string DevStudentEmail = "student@uom.example";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Seed:StudentEmail", DevStudentEmail);
        builder.UseSetting("Seed:StudentPassword", "TestStudent123");
    }
}

/// <summary>Every seeded batch is filled with students who have index numbers. Needs Docker Desktop running.</summary>
public class SampleStudentsSeedTests(SampleStudentsSeedFactory factory) : IClassFixture<SampleStudentsSeedFactory>
{
    private async Task SeedAsync()
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<SampleStudentsSeeder>().SeedAsync();
    }

    [Fact]
    public async Task Every_seeded_batch_is_filled_to_its_size_with_unique_index_numbers_once()
    {
        await SeedAsync();
        await SeedAsync(); // running again adds nothing

        await factory.WithDbAsync(async db =>
        {
            // The academic seed's 12 batches (this test class has a database of its own).
            var batches = await db.Batches.Select(b => new { b.Id, b.Size }).ToListAsync();
            Assert.Equal(12, batches.Count);

            foreach (var batch in batches)
            {
                var withIndex = await db.Users.CountAsync(u => u.BatchId == batch.Id && u.IndexNumber != null);
                Assert.True(withIndex >= batch.Size, $"Batch {batch.Id}: {withIndex} of {batch.Size} students have an index number.");
            }

            var indexes = await db.Users.Where(u => u.IndexNumber != null).Select(u => u.IndexNumber!).ToListAsync();
            Assert.Equal(indexes.Count, indexes.Distinct().Count());
            Assert.All(indexes, i => Assert.Matches("^[0-9]{6}[A-Z]$", i));

            var dev = await db.Users.SingleAsync(u => u.Email == SampleStudentsSeedFactory.DevStudentEmail);
            Assert.Equal("244087I", dev.IndexNumber);
            Assert.Equal(110, await db.Users.CountAsync(u => u.BatchId == DbSeeder.DevStudentBatchId));
        });
    }

    [Fact]
    public async Task Sample_students_cannot_sign_in()
    {
        await SeedAsync();
        var client = await factory.ClientAsync(email: null);

        var response = await client.PostAsJsonAsync("/api/auth/login",
            new { email = "student001.it24@student.example", password = "anything123A" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
