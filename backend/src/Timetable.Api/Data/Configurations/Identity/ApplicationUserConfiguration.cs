using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Data.Configurations.Identity;

public class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    private const int KeycloakIdLength = 36;

    public void Configure(EntityTypeBuilder<ApplicationUser> b)
    {
        // A student's batch. Batches are soft-deleted, so the link is optional.
        b.HasOne<Batch>()
            .WithMany()
            .HasForeignKey(u => u.BatchId)
            .OnDelete(DeleteBehavior.SetNull);

        // Unique where set, so staff (null) are not affected.
        b.Property(u => u.IndexNumber).HasMaxLength(16);
        b.HasIndex(u => u.IndexNumber).IsUnique().HasFilter("\"IndexNumber\" IS NOT NULL");

        // Worked out from DeactivatedAt, not a column.
        b.Ignore(u => u.IsActive);

        // One timetable account per Keycloak account. Keycloak ids are UUIDs (36 characters).
        b.Property(u => u.KeycloakId).HasMaxLength(KeycloakIdLength);
        b.HasIndex(u => u.KeycloakId).IsUnique().HasFilter("\"KeycloakId\" IS NOT NULL");
    }
}
