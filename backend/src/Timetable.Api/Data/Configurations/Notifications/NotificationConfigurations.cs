using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Timetable.Api.Domain.Common;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Domain.Notifications;

namespace Timetable.Api.Data.Configurations.Notifications;

public class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> b)
    {
        b.Property(x => x.UserId).HasMaxLength(450).IsRequired();
        b.Property(x => x.Title).HasMaxLength(200).IsRequired();
        b.Property(x => x.Body).HasMaxLength(TextLimits.NoticeBody).IsRequired();
        b.Property(x => x.Link).HasMaxLength(TextLimits.Link);

        // The bell icon asks "how many unread for me?" on every page.
        b.HasIndex(x => new { x.UserId, x.ReadAt });

        b.HasOne<ApplicationUser>().WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class NotificationPreferenceConfiguration : IEntityTypeConfiguration<NotificationPreference>
{
    public void Configure(EntityTypeBuilder<NotificationPreference> b)
    {
        b.Property(x => x.UserId).HasMaxLength(450).IsRequired();
        b.HasIndex(x => x.UserId).IsUnique().HasFilter("deleted_at IS NULL");

        b.HasOne<ApplicationUser>().WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class ClassReminderConfiguration : IEntityTypeConfiguration<ClassReminder>
{
    public void Configure(EntityTypeBuilder<ClassReminder> b)
    {
        // The guard against reminding twice, even if two API instances run at once.
        b.HasIndex(x => new { x.OccurrenceId, x.StartsAt }).IsUnique().HasFilter("deleted_at IS NULL");

        b.HasOne(x => x.Occurrence).WithMany().HasForeignKey(x => x.OccurrenceId).OnDelete(DeleteBehavior.Cascade);
    }
}
