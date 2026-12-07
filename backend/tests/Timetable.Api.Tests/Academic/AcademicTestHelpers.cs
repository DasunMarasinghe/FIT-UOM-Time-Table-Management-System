using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Timetable.Api.Contracts.Auth;

namespace Timetable.Api.Tests.Academic;

/// <summary>Small helpers shared by the academic-data tests.</summary>
internal static class AcademicTestHelpers
{
    public static async Task<HttpClient> SignedInAsync<T>(this WebApplicationFactory<T> factory, string email, string password)
        where T : class
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);
        return client;
    }

    public static async Task<JsonElement> Ok(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status, $"{response.StatusCode}: {text}");
        return text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone();
    }

    public static async Task<JsonElement> Problem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status, $"{response.StatusCode}: {text}");
        var body = JsonDocument.Parse(text).RootElement.Clone();
        Assert.Equal(code, body.GetProperty("code").GetString());
        return body;
    }

    /// <summary>A random upper-case code, so tests never collide with seed data or each other.</summary>
    public static string Letters(int length) =>
        new(Enumerable.Range(0, length).Select(_ => (char)('A' + Random.Shared.Next(26))).ToArray());

    public static DateOnly NextMonday(DateOnly from)
    {
        while (from.DayOfWeek != DayOfWeek.Monday) from = from.AddDays(1);
        return from;
    }
}
