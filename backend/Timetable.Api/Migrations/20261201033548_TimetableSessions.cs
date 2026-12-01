using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Timetable.Api.Migrations
{
    /// <inheritdoc />
    public partial class TimetableSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "sessions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    offering_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lecturer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    hall_id = table.Column<Guid>(type: "uuid", nullable: false),
                    day_of_week = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    start_time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    end_time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    session_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    recurrence = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    once_date = table.Column<DateOnly>(type: "date", nullable: true),
                    source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    is_online = table.Column<bool>(type: "boolean", nullable: false),
                    group_number = table.Column<int>(type: "integer", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sessions", x => x.id);
                    table.CheckConstraint("ck_sessions_group", "group_number IS NULL OR group_number BETWEEN 1 AND 20");
                    table.CheckConstraint("ck_sessions_times", "end_time > start_time");
                    table.ForeignKey(
                        name: "FK_sessions_lecturers_lecturer_id",
                        column: x => x.lecturer_id,
                        principalTable: "lecturers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sessions_offerings_offering_id",
                        column: x => x.offering_id,
                        principalTable: "offerings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "occurrences",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    hall_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lecturer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    batch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    group_number = table.Column<int>(type: "integer", nullable: true),
                    is_online = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_occurrences", x => x.id);
                    table.CheckConstraint("ck_occurrences_group", "group_number IS NULL OR group_number BETWEEN 1 AND 20");
                    table.CheckConstraint("ck_occurrences_times", "ends_at > starts_at");
                    table.ForeignKey(
                        name: "FK_occurrences_batches_batch_id",
                        column: x => x.batch_id,
                        principalTable: "batches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_occurrences_lecturers_lecturer_id",
                        column: x => x.lecturer_id,
                        principalTable: "lecturers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_occurrences_sessions_session_id",
                        column: x => x.session_id,
                        principalTable: "sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_occurrences_batch_id_starts_at",
                table: "occurrences",
                columns: new[] { "batch_id", "starts_at" });

            migrationBuilder.CreateIndex(
                name: "IX_occurrences_hall_id_starts_at",
                table: "occurrences",
                columns: new[] { "hall_id", "starts_at" });

            migrationBuilder.CreateIndex(
                name: "IX_occurrences_lecturer_id_starts_at",
                table: "occurrences",
                columns: new[] { "lecturer_id", "starts_at" });

            migrationBuilder.CreateIndex(
                name: "IX_occurrences_session_id",
                table: "occurrences",
                column: "session_id");

            migrationBuilder.CreateIndex(
                name: "IX_sessions_hall_id",
                table: "sessions",
                column: "hall_id");

            migrationBuilder.CreateIndex(
                name: "IX_sessions_lecturer_id",
                table: "sessions",
                column: "lecturer_id");

            migrationBuilder.CreateIndex(
                name: "IX_sessions_offering_id",
                table: "sessions",
                column: "offering_id");

            // Clash prevention in the database (needs btree_gist, added by AcademicSchema).
            // Two live classes may not overlap in the same hall, for the same lecturer, or for
            // the same batch. Times are [starts_at, ends_at), so 09:15-10:15 and 10:15-11:15 do
            // not overlap. For batches, a whole-batch class (group_number NULL) covers groups
            // 0-999, while group n covers only n, so G1 and G2 may meet at the same time.
            // The 15-minute gap, lunch and Union Hour rules are checked by the API only.
            const string live = "WHERE (status <> 'CANCELLED' AND deleted_at IS NULL)";
            const string during = "tstzrange(starts_at, ends_at, '[)') WITH &&";

            migrationBuilder.Sql(
                $"ALTER TABLE occurrences ADD CONSTRAINT ex_occurrences_hall " +
                $"EXCLUDE USING gist (hall_id WITH =, {during}) {live};");

            migrationBuilder.Sql(
                $"ALTER TABLE occurrences ADD CONSTRAINT ex_occurrences_lecturer " +
                $"EXCLUDE USING gist (lecturer_id WITH =, {during}) {live};");

            migrationBuilder.Sql(
                $"ALTER TABLE occurrences ADD CONSTRAINT ex_occurrences_batch " +
                $"EXCLUDE USING gist (batch_id WITH =, " +
                $"int4range(coalesce(group_number, 0), coalesce(group_number + 1, 1000)) WITH &&, " +
                $"{during}) {live};");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE occurrences DROP CONSTRAINT IF EXISTS ex_occurrences_batch;");
            migrationBuilder.Sql("ALTER TABLE occurrences DROP CONSTRAINT IF EXISTS ex_occurrences_lecturer;");
            migrationBuilder.Sql("ALTER TABLE occurrences DROP CONSTRAINT IF EXISTS ex_occurrences_hall;");

            migrationBuilder.DropTable(
                name: "occurrences");

            migrationBuilder.DropTable(
                name: "sessions");
        }
    }
}
