using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MareAuto.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AgendamentoPublico : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "contact_vehicle_category",
                schema: "auto",
                table: "appointments",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "contact_vehicle_description",
                schema: "auto",
                table: "appointments",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "contact_vehicle_plate",
                schema: "auto",
                table: "appointments",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "public_booking_slot_key",
                schema: "auto",
                table: "appointments",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "public_request_ip",
                schema: "auto",
                table: "appointments",
                type: "character varying(45)",
                maxLength: 45,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "public_requested_at",
                schema: "auto",
                table: "appointments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "public_booking_settings",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    public_token_version = table.Column<int>(type: "integer", nullable: false),
                    allowed_service_ids = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    allowed_vehicle_categories = table.Column<string[]>(type: "text[]", nullable: false),
                    min_lead_hours = table.Column<int>(type: "integer", nullable: false),
                    max_lead_days = table.Column<int>(type: "integer", nullable: false),
                    slot_duration_minutes = table.Column<int>(type: "integer", nullable: false),
                    slot_capacity = table.Column<int>(type: "integer", nullable: false),
                    auto_confirm = table.Column<bool>(type: "boolean", nullable: false),
                    notify_group = table.Column<bool>(type: "boolean", nullable: false),
                    notify_phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    notify_roles = table.Column<string[]>(type: "text[]", nullable: false),
                    require_plate = table.Column<bool>(type: "boolean", nullable: false),
                    max_open_requests_per_phone = table.Column<int>(type: "integer", nullable: false),
                    max_requests_per_ip_per_day = table.Column<int>(type: "integer", nullable: false),
                    welcome_text = table.Column<string>(type: "character varying(280)", maxLength: 280, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_public_booking_settings", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_appointments_tenant_id_contact_phone_date",
                schema: "auto",
                table: "appointments",
                columns: new[] { "tenant_id", "contact_phone", "date" });

            migrationBuilder.CreateIndex(
                name: "IX_appointments_tenant_id_public_booking_slot_key",
                schema: "auto",
                table: "appointments",
                columns: new[] { "tenant_id", "public_booking_slot_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_public_booking_settings_tenant_id",
                schema: "auto",
                table: "public_booking_settings",
                column: "tenant_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "public_booking_settings",
                schema: "auto");

            migrationBuilder.DropIndex(
                name: "IX_appointments_tenant_id_contact_phone_date",
                schema: "auto",
                table: "appointments");

            migrationBuilder.DropIndex(
                name: "IX_appointments_tenant_id_public_booking_slot_key",
                schema: "auto",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "contact_vehicle_category",
                schema: "auto",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "contact_vehicle_description",
                schema: "auto",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "contact_vehicle_plate",
                schema: "auto",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "public_booking_slot_key",
                schema: "auto",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "public_request_ip",
                schema: "auto",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "public_requested_at",
                schema: "auto",
                table: "appointments");
        }
    }
}
