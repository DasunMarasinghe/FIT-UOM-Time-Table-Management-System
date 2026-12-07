using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Data.Configurations.Academic;

// Column names here are written in snake_case because filters are raw SQL.
// Unique indexes skip soft-deleted rows, so a deleted code can be reused.

internal static class SqlFilters
{
    public const string NotDeleted = "deleted_at IS NULL";
}

public class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> b)
    {
        b.Property(x => x.Code).HasMaxLength(10).IsRequired();
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.HasIndex(x => x.Code).IsUnique().HasFilter(SqlFilters.NotDeleted);
    }
}

public class DegreeProgrammeConfiguration : IEntityTypeConfiguration<DegreeProgramme>
{
    public void Configure(EntityTypeBuilder<DegreeProgramme> b)
    {
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.HasIndex(x => x.Code).IsUnique().HasFilter(SqlFilters.NotDeleted);

        b.HasOne(x => x.Department).WithMany(d => d.DegreeProgrammes)
            .HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class BatchConfiguration : IEntityTypeConfiguration<Batch>
{
    public void Configure(EntityTypeBuilder<Batch> b)
    {
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.HasIndex(x => new { x.DegreeProgrammeId, x.IntakeYear }).IsUnique().HasFilter(SqlFilters.NotDeleted);
        b.HasIndex(x => x.IntakeYear);

        b.HasOne(x => x.DegreeProgramme).WithMany(p => p.Batches)
            .HasForeignKey(x => x.DegreeProgrammeId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class SubjectConfiguration : IEntityTypeConfiguration<Subject>
{
    public void Configure(EntityTypeBuilder<Subject> b)
    {
        b.Property(x => x.Code).HasMaxLength(6).IsRequired();
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.Credits).HasPrecision(3, 1);
        b.HasIndex(x => x.Code).IsUnique().HasFilter(SqlFilters.NotDeleted);

        b.HasOne(x => x.Department).WithMany(d => d.Subjects)
            .HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class SemesterConfiguration : IEntityTypeConfiguration<Semester>
{
    public void Configure(EntityTypeBuilder<Semester> b)
    {
        b.Property(x => x.AcademicYear).HasMaxLength(9).IsRequired();
        b.HasIndex(x => new { x.AcademicYear, x.Number }).IsUnique().HasFilter(SqlFilters.NotDeleted);

        // Only one semester can be ACTIVE at a time.
        b.HasIndex(x => x.Status)
            .IsUnique()
            .HasFilter("status = 'ACTIVE' AND deleted_at IS NULL")
            .HasDatabaseName("ux_semesters_single_active");

        b.ToTable(t => t.HasCheckConstraint("ck_semesters_dates", "end_date > start_date"));
    }
}

public class AcademicCalendarEventConfiguration : IEntityTypeConfiguration<AcademicCalendarEvent>
{
    public void Configure(EntityTypeBuilder<AcademicCalendarEvent> b)
    {
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.HasIndex(x => new { x.SemesterId, x.StartsOn });

        b.HasOne(x => x.Semester).WithMany(s => s.CalendarEvents)
            .HasForeignKey(x => x.SemesterId).OnDelete(DeleteBehavior.Restrict);

        b.ToTable(t => t.HasCheckConstraint("ck_academic_calendar_events_dates", "ends_on >= starts_on"));
    }
}

public class LecturerConfiguration : IEntityTypeConfiguration<Lecturer>
{
    public void Configure(EntityTypeBuilder<Lecturer> b)
    {
        b.Property(x => x.FullName).HasMaxLength(150).IsRequired();
        b.Property(x => x.Email).HasMaxLength(256);
        b.Property(x => x.Title).HasMaxLength(20).IsRequired();
        b.Property(x => x.UserId).HasMaxLength(450);

        b.HasIndex(x => x.UserId).IsUnique().HasFilter("user_id IS NOT NULL AND deleted_at IS NULL");
        b.HasIndex(x => x.Email).IsUnique().HasFilter("email IS NOT NULL AND deleted_at IS NULL");
        b.HasIndex(x => x.DepartmentId);

        b.HasOne(x => x.Department).WithMany(d => d.Lecturers)
            .HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);

        // Link to the Identity account (AspNetUsers). Removing the account keeps the lecturer row.
        b.HasOne<ApplicationUser>().WithMany()
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class OfferingConfiguration : IEntityTypeConfiguration<Offering>
{
    public void Configure(EntityTypeBuilder<Offering> b)
    {
        b.HasIndex(x => new { x.SemesterId, x.SubjectId, x.BatchId }).IsUnique().HasFilter(SqlFilters.NotDeleted);
        b.HasIndex(x => x.BatchId);
        b.HasIndex(x => x.SubjectId);

        b.HasOne(x => x.Semester).WithMany(s => s.Offerings)
            .HasForeignKey(x => x.SemesterId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Subject).WithMany(s => s.Offerings)
            .HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Batch).WithMany(bt => bt.Offerings)
            .HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.Restrict);
    }
}
