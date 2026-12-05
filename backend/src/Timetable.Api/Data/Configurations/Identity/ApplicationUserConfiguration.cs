using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Data.Configurations.Identity;

public class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> b)
    {
        // A student's batch. Batches are soft-deleted, so the link is optional.
        b.HasOne<Batch>()
            .WithMany()
            .HasForeignKey(u => u.BatchId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
