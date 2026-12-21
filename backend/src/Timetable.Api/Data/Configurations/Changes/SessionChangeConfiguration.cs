using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Timetable.Api.Domain.Changes;
using Timetable.Api.Domain.Common;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Data.Configurations.Changes;

public class SessionChangeConfiguration : IEntityTypeConfiguration<SessionChange>
{
    public void Configure(EntityTypeBuilder<SessionChange> b)
    {
        b.Property(x => x.Reason).HasMaxLength(TextLimits.Reason).IsRequired();
        b.Property(x => x.ChangedByUserId).HasMaxLength(450).IsRequired();

        b.HasIndex(x => x.OccurrenceId);
        b.HasIndex(x => x.PreviousDate);

        b.HasOne(x => x.Occurrence).WithMany().HasForeignKey(x => x.OccurrenceId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.PreviousHall).WithMany().HasForeignKey(x => x.PreviousHallId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.NewHall).WithMany().HasForeignKey(x => x.NewHallId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ApplicationUser>().WithMany()
            .HasForeignKey(x => x.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
