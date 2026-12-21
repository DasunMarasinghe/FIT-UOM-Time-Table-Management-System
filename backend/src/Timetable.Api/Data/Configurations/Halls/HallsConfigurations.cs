using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Timetable.Api.Data.Configurations.Academic;
using Timetable.Api.Domain.Common;
using Timetable.Api.Domain.Halls;

namespace Timetable.Api.Data.Configurations.Halls;

// Member 4: halls and lecturer allocation.
// Column names in filters and checks are snake_case because they are raw SQL.
// Unique indexes skip soft-deleted rows, so a deleted name can be reused.

public class BuildingConfiguration : IEntityTypeConfiguration<Building>
{
    public void Configure(EntityTypeBuilder<Building> b)
    {
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Location).HasMaxLength(200);
        b.Property(x => x.ManagerId).HasMaxLength(450);

        b.HasIndex(x => x.Name).IsUnique().HasFilter(SqlFilters.NotDeleted);
        b.HasIndex(x => x.ManagerId);
    }
}

public class HallConfiguration : IEntityTypeConfiguration<Hall>
{
    public void Configure(EntityTypeBuilder<Hall> b)
    {
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();

        b.HasIndex(x => x.Name).IsUnique().HasFilter(SqlFilters.NotDeleted);
        b.HasIndex(x => x.BuildingId);

        b.HasOne(x => x.Building).WithMany(x => x.Halls)
            .HasForeignKey(x => x.BuildingId).OnDelete(DeleteBehavior.Restrict);

        b.ToTable(t => t.HasCheckConstraint("ck_halls_capacity", "capacity > 0"));
    }
}

public class EquipmentConfiguration : IEntityTypeConfiguration<Equipment>
{
    public void Configure(EntityTypeBuilder<Equipment> b)
    {
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.HasIndex(x => x.Name).IsUnique().HasFilter(SqlFilters.NotDeleted);
    }
}

public class HallEquipmentConfiguration : IEntityTypeConfiguration<HallEquipment>
{
    public void Configure(EntityTypeBuilder<HallEquipment> b)
    {
        b.HasIndex(x => new { x.HallId, x.EquipmentId }).IsUnique().HasFilter(SqlFilters.NotDeleted);
        b.HasIndex(x => x.EquipmentId);

        b.HasOne(x => x.Hall).WithMany(x => x.Equipment)
            .HasForeignKey(x => x.HallId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Equipment).WithMany()
            .HasForeignKey(x => x.EquipmentId).OnDelete(DeleteBehavior.Restrict);

        b.ToTable(t => t.HasCheckConstraint("ck_hall_equipment_quantity", "quantity > 0"));
    }
}

public class HallAvailabilityConfiguration : IEntityTypeConfiguration<HallAvailability>
{
    public void Configure(EntityTypeBuilder<HallAvailability> b)
    {
        b.HasIndex(x => new { x.HallId, x.DayOfWeek });

        b.HasOne(x => x.Hall).WithMany(x => x.Availability)
            .HasForeignKey(x => x.HallId).OnDelete(DeleteBehavior.Restrict);

        b.ToTable(t =>
        {
            t.HasCheckConstraint("ck_hall_availability_times", "end_time > start_time");
            t.HasCheckConstraint("ck_hall_availability_dates",
                "effective_from IS NULL OR effective_to IS NULL OR effective_to >= effective_from");
        });
    }
}

public class HallMaintenanceConfiguration : IEntityTypeConfiguration<HallMaintenance>
{
    public void Configure(EntityTypeBuilder<HallMaintenance> b)
    {
        b.Property(x => x.Reason).HasMaxLength(TextLimits.Reason).IsRequired();
        b.Property(x => x.RecordedBy).HasMaxLength(450);

        b.HasIndex(x => new { x.HallId, x.StartsAt });

        b.HasOne(x => x.Hall).WithMany(x => x.Maintenance)
            .HasForeignKey(x => x.HallId).OnDelete(DeleteBehavior.Restrict);

        b.ToTable(t => t.HasCheckConstraint("ck_hall_maintenance_times", "ends_at > starts_at"));
    }
}

public class LecturerAvailabilityConfiguration : IEntityTypeConfiguration<LecturerAvailability>
{
    public void Configure(EntityTypeBuilder<LecturerAvailability> b)
    {
        b.Property(x => x.Reason).HasMaxLength(TextLimits.Note);

        b.HasIndex(x => new { x.LecturerId, x.DayOfWeek });

        b.HasOne(x => x.Lecturer).WithMany()
            .HasForeignKey(x => x.LecturerId).OnDelete(DeleteBehavior.Restrict);

        b.ToTable(t => t.HasCheckConstraint("ck_lecturer_availability_times", "end_time > start_time"));
    }
}

public class AllocationConfiguration : IEntityTypeConfiguration<Allocation>
{
    public void Configure(EntityTypeBuilder<Allocation> b)
    {
        b.HasIndex(x => new { x.OfferingId, x.LecturerId }).IsUnique().HasFilter(SqlFilters.NotDeleted);
        b.HasIndex(x => x.LecturerId);

        b.HasOne(x => x.Offering).WithMany()
            .HasForeignKey(x => x.OfferingId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Lecturer).WithMany()
            .HasForeignKey(x => x.LecturerId).OnDelete(DeleteBehavior.Restrict);

        b.ToTable(t => t.HasCheckConstraint("ck_allocations_weekly_hours", "weekly_hours BETWEEN 1 AND 40"));
    }
}
