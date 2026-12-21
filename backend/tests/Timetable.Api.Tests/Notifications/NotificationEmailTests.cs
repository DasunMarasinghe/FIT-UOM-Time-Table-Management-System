using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Timetable.Api.Contracts.Notifications;
using Timetable.Api.Data;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Domain.Notifications;
using Timetable.Api.Services.Notifications;
using Timetable.Api.Services.Notifications.Email;
using Timetable.Api.Tests.Infrastructure;

namespace Timetable.Api.Tests.Notifications;

public class NotificationEmailTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private sealed class FakeSender : IEmailSender
    {
        public List<EmailMessage> Sent { get; } = [];

        public int FailuresLeft { get; set; }

        public Task SendAsync(EmailMessage message, CancellationToken ct)
        {
            if (FailuresLeft > 0)
            {
                FailuresLeft--;
                throw new InvalidOperationException("SMTP server unavailable");
            }

            Sent.Add(message);
            return Task.CompletedTask;
        }
    }

    /// <summary>A clock set a fixed time ahead of now.</summary>
    private sealed class AheadClock(TimeSpan ahead) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + ahead;
    }

    private async Task<string> NewUserIdAsync()
    {
        var email = $"mail-{Guid.NewGuid():N}@test.local";
        await factory.CreateUserAsync(email, "TestUser123", Roles.Student);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return (await db.Users.SingleAsync(u => u.Email == email)).Id;
    }

    private async Task NotifyAsync(string userId, string? link = "/timetable")
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<INotificationService>()
            .NotifyAsync([userId], NotificationType.TimetableChange, "IN2101 moved", "IN2101 on Mon 12 Jan moved to Hall 02", link);
    }

    /// <summary>Runs one batch and returns the user's notices afterwards.</summary>
    private async Task<List<Notification>> DispatchAsync(FakeSender sender, string userId, TimeSpan? clockAhead = null)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dispatcher = new NotificationEmailDispatcher(
            db,
            sender,
            Options.Create(new EmailOptions { AppBaseUrl = "http://app.test" }),
            new AheadClock(clockAhead ?? TimeSpan.Zero),
            NullLogger<NotificationEmailDispatcher>.Instance);

        await dispatcher.DispatchBatchAsync(CancellationToken.None);
        return await db.Notifications.AsNoTracking().Where(n => n.UserId == userId).ToListAsync();
    }

    [Fact]
    public async Task A_pending_notice_is_emailed_once_with_a_full_link()
    {
        var user = await NewUserIdAsync();
        await NotifyAsync(user);
        var sender = new FakeSender();

        var notices = await DispatchAsync(sender, user);
        await DispatchAsync(sender, user); // a second run must not send it again

        var mail = Assert.Single(sender.Sent, m => m.Subject == "IN2101 moved" && m.ToAddress.StartsWith("mail-"));
        Assert.Contains("http://app.test/timetable", mail.TextBody);
        var notice = Assert.Single(notices);
        Assert.Equal(EmailStatus.Sent, notice.EmailStatus);
        Assert.NotNull(notice.EmailedAt);
    }

    [Fact]
    public async Task Users_who_turned_email_off_are_skipped_but_keep_the_in_app_notice()
    {
        var user = await NewUserIdAsync();
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<NotificationService>()
                .SavePreferencesAsync(user, new NotificationPreferencesDto(true, true, true, EmailEnabled: false), CancellationToken.None);
        }

        await NotifyAsync(user);
        var sender = new FakeSender();

        var notice = Assert.Single(await DispatchAsync(sender, user));

        Assert.Equal(EmailStatus.Skipped, notice.EmailStatus);
        Assert.DoesNotContain(sender.Sent, m => m.ToAddress.Contains(user));
    }

    [Fact]
    public async Task A_failed_send_is_retried_and_marked_failed_after_three_attempts()
    {
        var user = await NewUserIdAsync();
        await NotifyAsync(user);
        var sender = new FakeSender { FailuresLeft = 100 };

        var afterOne = Assert.Single(await DispatchAsync(sender, user));
        Assert.Equal(EmailStatus.Pending, afterOne.EmailStatus);
        Assert.Equal(1, afterOne.EmailAttempts);
        Assert.Equal("SMTP server unavailable", afterOne.EmailError);

        await DispatchAsync(sender, user);
        var afterThree = Assert.Single(await DispatchAsync(sender, user));

        Assert.Equal(EmailStatus.Failed, afterThree.EmailStatus);
        Assert.Equal(3, afterThree.EmailAttempts);
        Assert.Null(afterThree.EmailedAt);
    }

    [Fact]
    public async Task A_send_that_works_on_the_second_try_is_sent()
    {
        var user = await NewUserIdAsync();
        await NotifyAsync(user);
        var sender = new FakeSender { FailuresLeft = 1 };

        await DispatchAsync(sender, user);
        var notice = Assert.Single(await DispatchAsync(sender, user));

        Assert.Equal(EmailStatus.Sent, notice.EmailStatus);
        Assert.Null(notice.EmailError);
    }

    [Fact]
    public async Task Notices_older_than_48_hours_are_not_emailed()
    {
        var user = await NewUserIdAsync();
        await NotifyAsync(user);
        var sender = new FakeSender();

        var notice = Assert.Single(await DispatchAsync(sender, user, clockAhead: TimeSpan.FromHours(49)));

        Assert.Equal(EmailStatus.Skipped, notice.EmailStatus);
    }
}
