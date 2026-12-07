using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Timetable.Api.Migrations
{
    /// <inheritdoc />
    public partial class ClassRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "class_requests",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    requested_by_user_id = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                    offering_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lecturer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    hall_id = table.Column<Guid>(type: "uuid", nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    start_time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    end_time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    is_online = table.Column<bool>(type: "boolean", nullable: false),
                    group_number = table.Column<int>(type: "integer", nullable: true),
                    purpose = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    participants = table.Column<int>(type: "integer", nullable: true),
                    replaces_occurrence_id = table.Column<Guid>(type: "uuid", nullable: true),
                    required_approvals = table.Column<int>(type: "integer", nullable: false),
                    approvals_given = table.Column<int>(type: "integer", nullable: false),
                    round = table.Column<int>(type: "integer", nullable: false),
                    decision_comment = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    session_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_class_requests", x => x.id);
                    table.CheckConstraint("ck_class_requests_approvals", "required_approvals >= 1 AND approvals_given >= 0");
                    table.CheckConstraint("ck_class_requests_times", "end_time > start_time");
                    table.ForeignKey(
                        name: "FK_class_requests_AspNetUsers_requested_by_user_id",
                        column: x => x.requested_by_user_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_class_requests_halls_hall_id",
                        column: x => x.hall_id,
                        principalTable: "halls",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_class_requests_lecturers_lecturer_id",
                        column: x => x.lecturer_id,
                        principalTable: "lecturers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_class_requests_offerings_offering_id",
                        column: x => x.offering_id,
                        principalTable: "offerings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_class_requests_sessions_session_id",
                        column: x => x.session_id,
                        principalTable: "sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "approval_records",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    class_request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    step = table.Column<int>(type: "integer", nullable: false),
                    round = table.Column<int>(type: "integer", nullable: false),
                    approver_user_id = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                    decision = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    comment = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_approval_records", x => x.id);
                    table.ForeignKey(
                        name: "FK_approval_records_AspNetUsers_approver_user_id",
                        column: x => x.approver_user_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_approval_records_class_requests_class_request_id",
                        column: x => x.class_request_id,
                        principalTable: "class_requests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_approval_records_approver_user_id",
                table: "approval_records",
                column: "approver_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_approval_records_class_request_id_round_step",
                table: "approval_records",
                columns: new[] { "class_request_id", "round", "step" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_class_requests_hall_id",
                table: "class_requests",
                column: "hall_id");

            migrationBuilder.CreateIndex(
                name: "IX_class_requests_lecturer_id",
                table: "class_requests",
                column: "lecturer_id");

            migrationBuilder.CreateIndex(
                name: "IX_class_requests_offering_id",
                table: "class_requests",
                column: "offering_id");

            migrationBuilder.CreateIndex(
                name: "IX_class_requests_requested_by_user_id",
                table: "class_requests",
                column: "requested_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_class_requests_session_id",
                table: "class_requests",
                column: "session_id");

            migrationBuilder.CreateIndex(
                name: "IX_class_requests_status_date",
                table: "class_requests",
                columns: new[] { "status", "date" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "approval_records");

            migrationBuilder.DropTable(
                name: "class_requests");
        }
    }
}
