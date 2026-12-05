using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Timetable.Api.Domain.Calendar;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Data.Configurations.Calendar;

public class CalendarFeedConfiguration : IEntityTypeConfiguration<CalendarFeed>
{
    public void Configure(EntityTypeBuilder<CalendarFeed> b)
    {
        b.Property(x => x.UserId).HasMaxLength(450).IsRequired();
        b.Property(x => x.TokenHash).HasMaxLength(64).IsFixedLength().IsRequired();

        // Every feed request looks the token up by its hash.
        b.HasIndex(x => x.TokenHash).IsUnique();

        // One active (not revoked, not deleted) feed per user.
        b.HasIndex(x => x.UserId).IsUnique()
            .HasFilter("revoked_at IS NULL AND deleted_at IS NULL");

        b.HasOne<ApplicationUser>().WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
