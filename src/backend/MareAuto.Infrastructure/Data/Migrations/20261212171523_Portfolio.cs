using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MareAuto.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class Portfolio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "portfolio_settings",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    slug = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    is_published = table.Column<bool>(type: "boolean", nullable: false),
                    headline = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    about = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    cover_storage_key = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    show_prices = table.Column<bool>(type: "boolean", nullable: false),
                    highlights = table.Column<string[]>(type: "text[]", nullable: false),
                    categories_hidden = table.Column<string[]>(type: "text[]", nullable: false),
                    service_ids_hidden = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    hours = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    whatsapp_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    view_count = table.Column<int>(type: "integer", nullable: false),
                    last_viewed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_portfolio_settings", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_portfolio_settings_tenant_id_branch_id",
                schema: "auto",
                table: "portfolio_settings",
                columns: new[] { "tenant_id", "branch_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_portfolio_settings_tenant_id_slug",
                schema: "auto",
                table: "portfolio_settings",
                columns: new[] { "tenant_id", "slug" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_portfolio_settings_tenant_sem_filial",
                schema: "auto",
                table: "portfolio_settings",
                column: "tenant_id",
                unique: true,
                filter: "\"branch_id\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "portfolio_settings",
                schema: "auto");
        }
    }
}
