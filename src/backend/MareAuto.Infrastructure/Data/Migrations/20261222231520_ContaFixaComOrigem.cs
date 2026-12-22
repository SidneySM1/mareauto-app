using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MareAuto.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ContaFixaComOrigem : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "source_key",
                schema: "auto",
                table: "payable_schedules",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_payable_schedules_tenant_source_viva",
                schema: "auto",
                table: "payable_schedules",
                columns: new[] { "tenant_id", "source_key" },
                unique: true,
                filter: "source_key IS NOT NULL AND status <> 'Ended'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_payable_schedules_tenant_source_viva",
                schema: "auto",
                table: "payable_schedules");

            migrationBuilder.DropColumn(
                name: "source_key",
                schema: "auto",
                table: "payable_schedules");
        }
    }
}
