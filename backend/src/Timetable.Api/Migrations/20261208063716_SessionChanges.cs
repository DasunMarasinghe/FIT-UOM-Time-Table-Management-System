using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Timetable.Api.Migrations
{
    /// <inheritdoc />
    public partial class SessionChanges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "session_changes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurrence_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    changed_by_user_id = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                    previous_date = table.Column<DateOnly>(type: "date", nullable: false),
                    previous_start_time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    previous_end_time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    previous_hall_id = table.Column<Guid>(type: "uuid", nullable: false),
                    new_date = table.Column<DateOnly>(type: "date", nullable: true),
                    new_start_time = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    new_end_time = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    new_hall_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_session_changes", x => x.id);
                    table.ForeignKey(
                        name: "FK_session_changes_AspNetUsers_changed_by_user_id",
                        column: x => x.changed_by_user_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_session_changes_halls_new_hall_id",
                        column: x => x.new_hall_id,
                        principalTable: "halls",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_session_changes_halls_previous_hall_id",
                        column: x => x.previous_hall_id,
                        principalTable: "halls",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_session_changes_occurrences_occurrence_id",
                        column: x => x.occurrence_id,
                        principalTable: "occurrences",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_session_changes_changed_by_user_id",
                table: "session_changes",
                column: "changed_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_session_changes_new_hall_id",
                table: "session_changes",
                column: "new_hall_id");

            migrationBuilder.CreateIndex(
                name: "IX_session_changes_occurrence_id",
                table: "session_changes",
                column: "occurrence_id");

            migrationBuilder.CreateIndex(
                name: "IX_session_changes_previous_date",
                table: "session_changes",
                column: "previous_date");

            migrationBuilder.CreateIndex(
                name: "IX_session_changes_previous_hall_id",
                table: "session_changes",
                column: "previous_hall_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "session_changes");
        }
    }
}
