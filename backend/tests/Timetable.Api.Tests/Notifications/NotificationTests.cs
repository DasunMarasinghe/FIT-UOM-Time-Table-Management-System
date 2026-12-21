using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Auth;
using Timetable.Api.Contracts.Notifications;
using Timetable.Api.Data;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Domain.Notifications;
using Timetable.Api.Services.Notifications;

namespace Timetable.Api.Tests.Notifications;

public class NotificationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Password = "TestUser123";

    /// <summary>Creates a user, signs in, and returns their id and an HTTP client using their token.</summary>
    private async Task<(string Id, HttpClient Client)> NewUserAsync(string role = Roles.Student)
    {
        var email = $"user-{Guid.NewGuid():N}@test.local";
        await factory.CreateUserAsync(email, Password, role);

        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        login.EnsureSuccessStatusCode();
        var auth = (await login.Content.ReadFromJsonAsync<AuthResponse>())!;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        return (auth.User.Id, client);
    }

    private async Task<int> NotifyAsync(IEnumerable<string> userIds, NotificationType type, string? actor = null)
    {
        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<INotificationService>();
        return await service.NotifyAsync(userIds, type, "IN2101 moved", "IN2101 on Mon 12 Jan, 08:00, moved to Hall 02", "/timetable", actor);
    }

    private static async Task<PagedResult<NotificationDto>> ListAsync(HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<PagedResult<NotificationDto>>("/api/v1/notifications" + query, Json.Options))!;

    [Fact]
    public async Task Notify_skips_the_actor_and_duplicates()
    {
        var (student, studentClient) = await NewUserAsync();
        var (lecturer, lecturerClient) = await NewUserAsync(Roles.Lecturer);

        var created = await NotifyAsync([student, student, lecturer], NotificationType.TimetableChange, actor: lecturer);

        Assert.Equal(1, created);
        Assert.Single((await ListAsync(studentClient)).Items);
        Assert.Empty((await ListAsync(lecturerClient)).Items);
    }

    [Fact]
    public async Task Notify_skips_users_who_switched_that_type_off()
    {
        var (id, client) = await NewUserAsync();
        var off = new NotificationPreferencesDto(TimetableChanges: false, RequestDecisions: true, ClassReminders: true, EmailEnabled: true);
        (await client.PutAsJsonAsync("/api/v1/me/notification-preferences", off, Json.Options)).EnsureSuccessStatusCode();

        Assert.Equal(0, await NotifyAsync([id], NotificationType.TimetableChange));
        Assert.Equal(1, await NotifyAsync([id], NotificationType.RequestDecision));
    }

    [Fact]
    public async Task Users_only_see_their_own_notifications_newest_first()
    {
        var (me, client) = await NewUserAsync();
        var (other, _) = await NewUserAsync();
        await NotifyAsync([me], NotificationType.TimetableChange);
        await NotifyAsync([other], NotificationType.TimetableChange);
        await NotifyAsync([me], NotificationType.RequestDecision);

        var page = await ListAsync(client);

        Assert.Equal(2, page.Total);
        Assert.Equal(NotificationType.RequestDecision, page.Items[0].Type);
        Assert.Equal(NotificationType.TimetableChange, page.Items[1].Type);
    }

    [Fact]
    public async Task Mark_read_and_unread_count()
    {
        var (me, client) = await NewUserAsync();
        await NotifyAsync([me], NotificationType.TimetableChange);
        await NotifyAsync([me], NotificationType.TimetableChange);
        var first = (await ListAsync(client)).Items[0];

        (await client.PostAsync($"/api/v1/notifications/{first.Id}/read", null)).EnsureSuccessStatusCode();

        var count = await client.GetFromJsonAsync<UnreadCountDto>("/api/v1/notifications/unread-count", Json.Options);
        Assert.Equal(1, count!.Unread);
        Assert.Single((await ListAsync(client, "?unreadOnly=true")).Items);

        var marked = await (await client.PostAsync("/api/v1/notifications/read-all", null))
            .Content.ReadFromJsonAsync<MarkedReadDto>(Json.Options);
        Assert.Equal(1, marked!.Marked);
        Assert.Empty((await ListAsync(client, "?unreadOnly=true")).Items);
    }

    [Fact]
    public async Task Marking_someone_elses_notification_returns_404()
    {
        var (owner, ownerClient) = await NewUserAsync();
        var (_, otherClient) = await NewUserAsync();
        await NotifyAsync([owner], NotificationType.TimetableChange);
        var notice = (await ListAsync(ownerClient)).Items[0];

        var response = await otherClient.PostAsync($"/api/v1/notifications/{notice.Id}/read", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Null((await ListAsync(ownerClient)).Items[0].ReadAt);
    }

    [Fact]
    public async Task Preferences_default_to_on_and_can_be_saved()
    {
        var (_, client) = await NewUserAsync();

        var defaults = await client.GetFromJsonAsync<NotificationPreferencesDto>("/api/v1/me/notification-preferences", Json.Options);
        Assert.Equal(new NotificationPreferencesDto(true, true, true, true), defaults);

        var changed = new NotificationPreferencesDto(true, false, false, false);
        (await client.PutAsJsonAsync("/api/v1/me/notification-preferences", changed, Json.Options)).EnsureSuccessStatusCode();
        Assert.Equal(changed, await client.GetFromJsonAsync<NotificationPreferencesDto>("/api/v1/me/notification-preferences", Json.Options));
    }

    [Fact]
    public async Task Requests_without_a_token_get_401()
    {
        var response = await factory.CreateClient().GetAsync("/api/v1/notifications");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task New_roles_are_seeded()
    {
        var (_, client) = await NewUserAsync(Roles.Coordinator);
        var me = await client.GetFromJsonAsync<UserResponse>("/api/auth/me");

        Assert.Equal([Roles.Coordinator], me!.Roles);
    }
}

/// <summary>The API writes enums as UPPER_SNAKE ("TIMETABLE_CHANGE"); read them the same way.</summary>
internal static class Json
{
    public static readonly System.Text.Json.JsonSerializerOptions Options = new(System.Text.Json.JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.SnakeCaseUpper) },
    };
}
