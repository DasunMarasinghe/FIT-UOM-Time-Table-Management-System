using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Timetable.Api.Migrations
{
    /// <inheritdoc />
    public partial class ExamRoomsAsClasses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "exam_booking_id",
                table: "occurrences",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_occurrences_exam_booking_id",
                table: "occurrences",
                column: "exam_booking_id");

            migrationBuilder.AddForeignKey(
                name: "FK_occurrences_exam_bookings_exam_booking_id",
                table: "occurrences",
                column: "exam_booking_id",
                principalTable: "exam_bookings",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            // The rooms of one CA exam are separate classes at the same time, with the same
            // lecturer and batch. Recreate the lecturer and batch clash rules so two rows clash
            // only when they are NOT rooms of the same exam: an ordinary class compares by its
            // own id, so nothing changes for it. The hall rule is unchanged, so a room can still
            // never hold two classes or exams at once.
            migrationBuilder.Sql("ALTER TABLE occurrences DROP CONSTRAINT ex_occurrences_lecturer;");
            migrationBuilder.Sql("ALTER TABLE occurrences DROP CONSTRAINT ex_occurrences_batch;");

            migrationBuilder.Sql(
                $"ALTER TABLE occurrences ADD CONSTRAINT ex_occurrences_lecturer " +
                $"EXCLUDE USING gist (lecturer_id WITH =, {During}, {SameExam}) {Live};");

            migrationBuilder.Sql(
                $"ALTER TABLE occurrences ADD CONSTRAINT ex_occurrences_batch " +
                $"EXCLUDE USING gist (batch_id WITH =, {Groups}, {During}, {SameExam}) {Live};");

            // Exams booked before this change have only their first room as a class: tag it,
            // then add a class for every other room of a future, scheduled exam. A room that was
            // double-booked meanwhile is skipped (ON CONFLICT DO NOTHING keeps the existing
            // class) and stays visible in the exam's details without a class.
            migrationBuilder.Sql("""
                UPDATE occurrences o SET exam_booking_id = r.exam_booking_id
                FROM exam_rooms r
                WHERE r.occurrence_id = o.id AND r.deleted_at IS NULL;
                """);

            migrationBuilder.Sql("""
                INSERT INTO occurrences (id, session_id, date, starts_at, ends_at, hall_id, lecturer_id,
                    batch_id, group_number, is_online, status, exam_booking_id, created_at, updated_at)
                SELECT gen_random_uuid(), f.session_id, f.date, f.starts_at, f.ends_at, r.hall_id,
                    f.lecturer_id, f.batch_id, NULL, false, 'SCHEDULED', r.exam_booking_id, now(), now()
                FROM exam_rooms r
                JOIN exam_bookings e ON e.id = r.exam_booking_id
                JOIN occurrences f ON f.exam_booking_id = e.id AND f.deleted_at IS NULL
                WHERE r.occurrence_id IS NULL AND r.deleted_at IS NULL AND e.deleted_at IS NULL
                  AND e.status = 'SCHEDULED' AND e.starts_at > now()
                ON CONFLICT DO NOTHING;
                """);

            migrationBuilder.Sql("""
                UPDATE exam_rooms r SET occurrence_id = o.id
                FROM occurrences o
                WHERE r.occurrence_id IS NULL AND r.deleted_at IS NULL AND o.deleted_at IS NULL
                  AND o.exam_booking_id = r.exam_booking_id AND o.hall_id = r.hall_id;
                """);
        }

        private const string Live = "WHERE (status <> 'CANCELLED' AND deleted_at IS NULL)";
        private const string During = "tstzrange(starts_at, ends_at, '[)') WITH &&";
        private const string Groups = "int4range(coalesce(group_number, 0), coalesce(group_number + 1, 1000)) WITH &&";
        private const string SameExam = "(coalesce(exam_booking_id, id)) WITH <>";

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Back to one class per exam: keep the class of each exam's largest room, delete the
            // classes of its other rooms, then restore the original clash rules.
            migrationBuilder.Sql("""
                WITH ranked AS (
                    SELECT r.occurrence_id, row_number() OVER (
                        PARTITION BY r.exam_booking_id ORDER BY r.capacity DESC, r.id) AS n
                    FROM exam_rooms r WHERE r.occurrence_id IS NOT NULL
                ), extra AS (SELECT occurrence_id FROM ranked WHERE n > 1)
                UPDATE exam_rooms SET occurrence_id = NULL WHERE occurrence_id IN (SELECT occurrence_id FROM extra);
                """);

            migrationBuilder.Sql("""
                DELETE FROM occurrences o
                WHERE o.exam_booking_id IS NOT NULL
                  AND NOT EXISTS (SELECT 1 FROM exam_rooms r WHERE r.occurrence_id = o.id);
                """);

            migrationBuilder.Sql("ALTER TABLE occurrences DROP CONSTRAINT ex_occurrences_lecturer;");
            migrationBuilder.Sql("ALTER TABLE occurrences DROP CONSTRAINT ex_occurrences_batch;");

            migrationBuilder.Sql(
                $"ALTER TABLE occurrences ADD CONSTRAINT ex_occurrences_lecturer " +
                $"EXCLUDE USING gist (lecturer_id WITH =, {During}) {Live};");

            migrationBuilder.Sql(
                $"ALTER TABLE occurrences ADD CONSTRAINT ex_occurrences_batch " +
                $"EXCLUDE USING gist (batch_id WITH =, {Groups}, {During}) {Live};");

            migrationBuilder.DropForeignKey(
                name: "FK_occurrences_exam_bookings_exam_booking_id",
                table: "occurrences");

            migrationBuilder.DropIndex(
                name: "IX_occurrences_exam_booking_id",
                table: "occurrences");

            migrationBuilder.DropColumn(
                name: "exam_booking_id",
                table: "occurrences");
        }
    }
}
