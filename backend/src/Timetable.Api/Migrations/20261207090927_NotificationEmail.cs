using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Timetable.Api.Migrations
{
    /// <inheritdoc />
    public partial class NotificationEmail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "email_attempts",
                table: "notifications",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "email_error",
                table: "notifications",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "email_status",
                table: "notifications",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "PENDING"); // existing notices: let the sender decide (older than 48 h are skipped)
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "email_attempts",
                table: "notifications");

            migrationBuilder.DropColumn(
                name: "email_error",
                table: "notifications");

            migrationBuilder.DropColumn(
                name: "email_status",
                table: "notifications");
        }
    }
}
