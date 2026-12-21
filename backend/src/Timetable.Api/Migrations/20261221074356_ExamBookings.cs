using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Timetable.Api.Migrations
{
    /// <inheritdoc />
    public partial class ExamBookings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "exam_bookings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    offering_id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: true),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    duration_minutes = table.Column<int>(type: "integer", nullable: false),
                    venue_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    seat_margin_percent = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    requested_by_user_id = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                    cancel_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_exam_bookings", x => x.id);
                    table.CheckConstraint("ck_exam_bookings_duration", "duration_minutes IN (60, 90, 120)");
                    table.CheckConstraint("ck_exam_bookings_margin", "seat_margin_percent BETWEEN 0 AND 50");
                    table.CheckConstraint("ck_exam_bookings_times", "ends_at > starts_at");
                    table.ForeignKey(
                        name: "FK_exam_bookings_AspNetUsers_requested_by_user_id",
                        column: x => x.requested_by_user_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_exam_bookings_offerings_offering_id",
                        column: x => x.offering_id,
                        principalTable: "offerings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_exam_bookings_sessions_session_id",
                        column: x => x.session_id,
                        principalTable: "sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "exam_rooms",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    exam_booking_id = table.Column<Guid>(type: "uuid", nullable: false),
                    hall_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurrence_id = table.Column<Guid>(type: "uuid", nullable: true),
                    first_index = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    last_index = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    student_count = table.Column<int>(type: "integer", nullable: false),
                    capacity = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_exam_rooms", x => x.id);
                    table.CheckConstraint("ck_exam_rooms_indexes", "first_index <= last_index");
                    table.CheckConstraint("ck_exam_rooms_students", "student_count >= 1 AND student_count <= capacity");
                    table.ForeignKey(
                        name: "FK_exam_rooms_exam_bookings_exam_booking_id",
                        column: x => x.exam_booking_id,
                        principalTable: "exam_bookings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_exam_rooms_halls_hall_id",
                        column: x => x.hall_id,
                        principalTable: "halls",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_exam_rooms_occurrences_occurrence_id",
                        column: x => x.occurrence_id,
                        principalTable: "occurrences",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_exam_bookings_offering_id_starts_at",
                table: "exam_bookings",
                columns: new[] { "offering_id", "starts_at" });

            migrationBuilder.CreateIndex(
                name: "IX_exam_bookings_requested_by_user_id",
                table: "exam_bookings",
                column: "requested_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_exam_bookings_session_id",
                table: "exam_bookings",
                column: "session_id");

            migrationBuilder.CreateIndex(
                name: "IX_exam_bookings_starts_at",
                table: "exam_bookings",
                column: "starts_at");

            migrationBuilder.CreateIndex(
                name: "IX_exam_rooms_exam_booking_id_hall_id",
                table: "exam_rooms",
                columns: new[] { "exam_booking_id", "hall_id" },
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_exam_rooms_hall_id",
                table: "exam_rooms",
                column: "hall_id");

            migrationBuilder.CreateIndex(
                name: "IX_exam_rooms_occurrence_id",
                table: "exam_rooms",
                column: "occurrence_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "exam_rooms");

            migrationBuilder.DropTable(
                name: "exam_bookings");
        }
    }
}
