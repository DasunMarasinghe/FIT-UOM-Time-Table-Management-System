using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Timetable.Api.Migrations
{
    /// <inheritdoc />
    public partial class KeycloakUserLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "KeycloakId",
                table: "AspNetUsers",
                type: "character varying(36)",
                maxLength: 36,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUsers_KeycloakId",
                table: "AspNetUsers",
                column: "KeycloakId",
                unique: true,
                filter: "\"KeycloakId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AspNetUsers_KeycloakId",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "KeycloakId",
                table: "AspNetUsers");
        }
    }
}
