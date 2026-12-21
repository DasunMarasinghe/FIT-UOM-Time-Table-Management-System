using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Timetable.Api.Domain.Common;
using Timetable.Api.Domain.Exams;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Data.Configurations.Exams;

// Member 2: CA exams. Column names in raw SQL are snake_case.
// The rooms themselves are protected from clashes by the occurrences they book, not here.

public class ExamBookingConfiguration : IEntityTypeConfiguration<ExamBooking>
{
    public void Configure(EntityTypeBuilder<ExamBooking> b)
    {
        b.ToTable(t =>
        {
            t.HasCheckConstraint("ck_exam_bookings_times", "ends_at > starts_at");
            t.HasCheckConstraint("ck_exam_bookings_duration", "duration_minutes IN (60, 90, 120)");
            t.HasCheckConstraint("ck_exam_bookings_margin", "seat_margin_percent BETWEEN 0 AND 50");
        });

        b.Property(x => x.RequestedByUserId).HasMaxLength(450).IsRequired();
        b.Property(x => x.CancelReason).HasMaxLength(TextLimits.Reason);

        // Lists by offering, and "upcoming exams" by time.
        b.HasIndex(x => new { x.OfferingId, x.StartsAt });
        b.HasIndex(x => x.StartsAt);

        b.HasOne(x => x.Offering).WithMany()
            .HasForeignKey(x => x.OfferingId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Session).WithMany()
            .HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne<ApplicationUser>().WithMany()
            .HasForeignKey(x => x.RequestedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class ExamRoomConfiguration : IEntityTypeConfiguration<ExamRoom>
{
    public void Configure(EntityTypeBuilder<ExamRoom> b)
    {
        b.ToTable(t =>
        {
            t.HasCheckConstraint("ck_exam_rooms_students", "student_count >= 1 AND student_count <= capacity");
            t.HasCheckConstraint("ck_exam_rooms_indexes", "first_index <= last_index");
        });

        b.Property(x => x.FirstIndex).HasMaxLength(16).IsRequired();
        b.Property(x => x.LastIndex).HasMaxLength(16).IsRequired();

        // A room appears once in an exam. Only live rows count, so a soft-deleted room
        // (e.g. after a move) does not block the same room being chosen again.
        b.HasIndex(x => new { x.ExamBookingId, x.HallId }).IsUnique().HasFilter("deleted_at IS NULL");
        b.HasIndex(x => x.HallId);

        b.HasOne(x => x.ExamBooking).WithMany(e => e.Rooms)
            .HasForeignKey(x => x.ExamBookingId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Hall).WithMany()
            .HasForeignKey(x => x.HallId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Occurrence).WithMany()
            .HasForeignKey(x => x.OccurrenceId).OnDelete(DeleteBehavior.SetNull);
    }
}
