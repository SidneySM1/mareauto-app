using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MareAuto.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class NiveisETecnico : Migration
    {
        // AJUSTE À MÃO, e o motivo importa: `customer_tiers_enabled` e `team_levels_enabled` saíram
        // do gerador com `defaultValue: false`, porque o `= true` do inicializador C# não vira
        // default no banco. Numa oficina que JÁ EXISTE as duas colunas nasceriam desligadas, e o dono
        // ligaria "Níveis" em Configurações › Módulos para não ver nada acontecer — sem erro nenhum,
        // que é a pior falha possível. Trocado para `true`: o módulo geral (`tiers_enabled`) segue
        // desligado, e quem o ligar já encontra os dois lados prontos.
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "customer_tiers_enabled",
                schema: "auto",
                table: "tenant_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "team_levels_enabled",
                schema: "auto",
                table: "tenant_settings",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "team_ranking_public",
                schema: "auto",
                table: "tenant_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "tiers_enabled",
                schema: "auto",
                table: "tenant_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "customer_tier_history",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    from_tier_id = table.Column<Guid>(type: "uuid", nullable: true),
                    to_tier_id = table.Column<Guid>(type: "uuid", nullable: true),
                    vip_after = table.Column<bool>(type: "boolean", nullable: true),
                    reason = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    automatic = table.Column<bool>(type: "boolean", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    changed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customer_tier_history", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "customer_tier_states",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tier_id = table.Column<Guid>(type: "uuid", nullable: true),
                    manual_tier_id = table.Column<Guid>(type: "uuid", nullable: true),
                    manual_until = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    manual_reason = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    manual_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    tier_since = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    out_of_rule_since = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    is_vip = table.Column<bool>(type: "boolean", nullable: false),
                    vip_since = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    vip_manual = table.Column<bool>(type: "boolean", nullable: true),
                    vip_until = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    vip_reason = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    vip_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    vip_out_of_rule_since = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    spent_last12m = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    services_last12m = table.Column<int>(type: "integer", nullable: false),
                    months_as_customer = table.Column<int>(type: "integer", nullable: false),
                    active_vehicles = table.Column<int>(type: "integer", nullable: false),
                    preventive_adherence = table.Column<int>(type: "integer", nullable: true),
                    nps_average = table.Column<decimal>(type: "numeric(4,2)", precision: 4, scale: 2, nullable: true),
                    converted_referrals = table.Column<int>(type: "integer", nullable: false),
                    overdue = table.Column<bool>(type: "boolean", nullable: false),
                    score = table.Column<int>(type: "integer", nullable: false),
                    calculated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customer_tier_states", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "customer_tiers",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    order = table.Column<int>(type: "integer", nullable: false),
                    color = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    is_default = table.Column<bool>(type: "boolean", nullable: false),
                    rules_json = table.Column<string>(type: "jsonb", nullable: false),
                    benefits_json = table.Column<string>(type: "jsonb", nullable: false),
                    grace_days = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customer_tiers", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "customer_vip_settings",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    color = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    automatic_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    rules_json = table.Column<string>(type: "jsonb", nullable: false),
                    benefits_json = table.Column<string>(type: "jsonb", nullable: false),
                    grace_days = table.Column<int>(type: "integer", nullable: false),
                    announce_to_customer = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customer_vip_settings", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "team_level_history",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_level_id = table.Column<Guid>(type: "uuid", nullable: true),
                    to_level_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    automatic = table.Column<bool>(type: "boolean", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    changed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    is_promotion = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_team_level_history", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "team_levels",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    order = table.Column<int>(type: "integer", nullable: false),
                    color = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    requirements_json = table.Column<string>(type: "jsonb", nullable: true),
                    effects_json = table.Column<string>(type: "jsonb", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_team_levels", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "team_member_profiles",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    team_level_id = table.Column<Guid>(type: "uuid", nullable: true),
                    points = table.Column<int>(type: "integer", nullable: false),
                    level_since = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    completed_orders = table.Column<int>(type: "integer", nullable: false),
                    time_adherence_percent = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: true),
                    warranty_return_percent = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: true),
                    checklist_complete_percent = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: true),
                    nps_average = table.Column<decimal>(type: "numeric(4,2)", precision: 4, scale: 2, nullable: true),
                    nps_answers = table.Column<int>(type: "integer", nullable: false),
                    on_time_percent = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: true),
                    metrics_json = table.Column<string>(type: "jsonb", nullable: true),
                    calculated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    suggested_level_id = table.Column<Guid>(type: "uuid", nullable: true),
                    suggested_reason = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    suggested_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_team_member_profiles", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "technical_links",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    brand = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    model_family = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    year_from = table.Column<int>(type: "integer", nullable: true),
                    year_to = table.Column<int>(type: "integer", nullable: true),
                    category = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    system = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    usage_count = table.Column<int>(type: "integer", nullable: false),
                    last_used_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_technical_links", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_customer_tier_history_tenant_id_changed_at",
                schema: "auto",
                table: "customer_tier_history",
                columns: new[] { "tenant_id", "changed_at" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_tier_history_tenant_id_customer_id_changed_at",
                schema: "auto",
                table: "customer_tier_history",
                columns: new[] { "tenant_id", "customer_id", "changed_at" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_tier_states_tenant_id_calculated_at",
                schema: "auto",
                table: "customer_tier_states",
                columns: new[] { "tenant_id", "calculated_at" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_tier_states_tenant_id_customer_id",
                schema: "auto",
                table: "customer_tier_states",
                columns: new[] { "tenant_id", "customer_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_customer_tier_states_tenant_id_is_vip",
                schema: "auto",
                table: "customer_tier_states",
                columns: new[] { "tenant_id", "is_vip" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_tier_states_tenant_id_tier_id",
                schema: "auto",
                table: "customer_tier_states",
                columns: new[] { "tenant_id", "tier_id" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_tiers_tenant_id_order",
                schema: "auto",
                table: "customer_tiers",
                columns: new[] { "tenant_id", "order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_customer_vip_settings_tenant_id",
                schema: "auto",
                table: "customer_vip_settings",
                column: "tenant_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_team_level_history_tenant_id_user_id_changed_at",
                schema: "auto",
                table: "team_level_history",
                columns: new[] { "tenant_id", "user_id", "changed_at" });

            migrationBuilder.CreateIndex(
                name: "IX_team_levels_tenant_id_is_active",
                schema: "auto",
                table: "team_levels",
                columns: new[] { "tenant_id", "is_active" });

            migrationBuilder.CreateIndex(
                name: "IX_team_levels_tenant_id_order",
                schema: "auto",
                table: "team_levels",
                columns: new[] { "tenant_id", "order" });

            migrationBuilder.CreateIndex(
                name: "IX_team_member_profiles_tenant_id_suggested_level_id",
                schema: "auto",
                table: "team_member_profiles",
                columns: new[] { "tenant_id", "suggested_level_id" });

            migrationBuilder.CreateIndex(
                name: "IX_team_member_profiles_tenant_id_team_level_id",
                schema: "auto",
                table: "team_member_profiles",
                columns: new[] { "tenant_id", "team_level_id" });

            migrationBuilder.CreateIndex(
                name: "IX_team_member_profiles_tenant_id_user_id",
                schema: "auto",
                table: "team_member_profiles",
                columns: new[] { "tenant_id", "user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_technical_links_tenant_marca",
                schema: "auto",
                table: "technical_links",
                columns: new[] { "tenant_id", "brand", "model_family" });

            migrationBuilder.CreateIndex(
                name: "ix_technical_links_tenant_uso",
                schema: "auto",
                table: "technical_links",
                columns: new[] { "tenant_id", "is_active", "usage_count", "created_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "customer_tier_history",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "customer_tier_states",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "customer_tiers",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "customer_vip_settings",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "team_level_history",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "team_levels",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "team_member_profiles",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "technical_links",
                schema: "auto");

            migrationBuilder.DropColumn(
                name: "customer_tiers_enabled",
                schema: "auto",
                table: "tenant_settings");

            migrationBuilder.DropColumn(
                name: "team_levels_enabled",
                schema: "auto",
                table: "tenant_settings");

            migrationBuilder.DropColumn(
                name: "team_ranking_public",
                schema: "auto",
                table: "tenant_settings");

            migrationBuilder.DropColumn(
                name: "tiers_enabled",
                schema: "auto",
                table: "tenant_settings");
        }
    }
}
