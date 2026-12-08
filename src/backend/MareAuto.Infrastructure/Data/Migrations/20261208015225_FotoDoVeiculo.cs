using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MareAuto.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class FotoDoVeiculo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "photo_attachment_id",
                schema: "auto",
                table: "vehicles",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "photo_storage_key",
                schema: "auto",
                table: "vehicles",
                type: "character varying(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "photo_taken_at",
                schema: "auto",
                table: "vehicles",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "photo_attachment_id",
                schema: "auto",
                table: "vehicles");

            migrationBuilder.DropColumn(
                name: "photo_storage_key",
                schema: "auto",
                table: "vehicles");

            migrationBuilder.DropColumn(
                name: "photo_taken_at",
                schema: "auto",
                table: "vehicles");
        }
    }
}
