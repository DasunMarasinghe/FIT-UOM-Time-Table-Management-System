using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Timetable.Api.Domain.Exams;
using Timetable.Api.Domain.Timetable;

namespace Timetable.Api.Data.Configurations.Timetable;

// Member 3: sessions and occurrences. Column names in raw SQL are snake_case.
// The exclusion constraints that block hall, lecturer and batch clashes are PostgreSQL-only,
// so they live in the TimetableSessions migration, not here.

public class SessionConfiguration : IEntityTypeConfiguration<Session>
{
    public void Configure(EntityTypeBuilder<Session> b)
    {
        b.HasIndex(x => x.OfferingId);
        b.HasIndex(x => x.LecturerId);
        b.HasIndex(x => x.HallId);

        b.HasOne(x => x.Offering).WithMany()
            .HasForeignKey(x => x.OfferingId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Lecturer).WithMany()
            .HasForeignKey(x => x.LecturerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Hall).WithMany()
            .HasForeignKey(x => x.HallId).OnDelete(DeleteBehavior.Restrict);

        b.ToTable(t =>
        {
            t.HasCheckConstraint("ck_sessions_times", "end_time > start_time");
            t.HasCheckConstraint("ck_sessions_group", "group_number IS NULL OR group_number BETWEEN 1 AND 20");
        });
    }
}

public class OccurrenceConfiguration : IEntityTypeConfiguration<Occurrence>
{
    public void Configure(EntityTypeBuilder<Occurrence> b)
    {
        b.HasIndex(x => x.SessionId);
        // Reports (07, 39) and the free-slot finder scan all occurrences in a date range.
        b.HasIndex(x => x.StartsAt);
        b.HasIndex(x => new { x.HallId, x.StartsAt });
        b.HasIndex(x => new { x.LecturerId, x.StartsAt });
        b.HasIndex(x => new { x.BatchId, x.StartsAt });

        b.HasOne(x => x.Session).WithMany(s => s.Occurrences)
            .HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Lecturer).WithMany()
            .HasForeignKey(x => x.LecturerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Batch).WithMany()
            .HasForeignKey(x => x.BatchId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Hall).WithMany()
            .HasForeignKey(x => x.HallId).OnDelete(DeleteBehavior.Restrict);

        // Rooms of one CA exam (see the ExamRoomsAsClasses migration for the clash rules).
        b.HasIndex(x => x.ExamBookingId);
        b.HasOne<ExamBooking>().WithMany()
            .HasForeignKey(x => x.ExamBookingId).OnDelete(DeleteBehavior.SetNull);

        b.ToTable(t =>
        {
            t.HasCheckConstraint("ck_occurrences_times", "ends_at > starts_at");
            t.HasCheckConstraint("ck_occurrences_group", "group_number IS NULL OR group_number BETWEEN 1 AND 20");
        });
    }
}
