using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Timetable.Api.Migrations
{
    /// <inheritdoc />
    public partial class StudentBatch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "BatchId",
                table: "AspNetUsers",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUsers_BatchId",
                table: "AspNetUsers",
                column: "BatchId");

            migrationBuilder.AddForeignKey(
                name: "FK_AspNetUsers_batches_BatchId",
                table: "AspNetUsers",
                column: "BatchId",
                principalTable: "batches",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AspNetUsers_batches_BatchId",
                table: "AspNetUsers");

            migrationBuilder.DropIndex(
                name: "IX_AspNetUsers_BatchId",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "BatchId",
                table: "AspNetUsers");
        }
    }
}
