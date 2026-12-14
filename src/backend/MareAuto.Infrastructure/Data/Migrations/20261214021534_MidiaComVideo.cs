using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MareAuto.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class MidiaComVideo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "transcode_attempts",
                schema: "auto",
                table: "attachments",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "transcode_error",
                schema: "auto",
                table: "attachments",
                type: "character varying(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "transcoded_at",
                schema: "auto",
                table: "attachments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_attachments_video_pendente",
                schema: "auto",
                table: "attachments",
                column: "created_at",
                filter: "kind = 'Video' AND transcoded_at IS NULL AND deleted_at IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_attachments_video_pendente",
                schema: "auto",
                table: "attachments");

            migrationBuilder.DropColumn(
                name: "transcode_attempts",
                schema: "auto",
                table: "attachments");

            migrationBuilder.DropColumn(
                name: "transcode_error",
                schema: "auto",
                table: "attachments");

            migrationBuilder.DropColumn(
                name: "transcoded_at",
                schema: "auto",
                table: "attachments");
        }
    }
}
