using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MareAuto.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class Fundacao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "auto");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,")
                .Annotation("Npgsql:PostgresExtension:unaccent", ",,");

            migrationBuilder.CreateTable(
                name: "activity_logs",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    entity_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    entity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    changes_json = table.Column<string>(type: "jsonb", nullable: true),
                    highlight = table.Column<bool>(type: "boolean", nullable: false),
                    ip = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                    at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_activity_logs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "branches",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    phone = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: true),
                    street = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    complement = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    district = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    city = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    state = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    zip_code = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    is_default = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_branches", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "number_sequences",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    next_value = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_number_sequences", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "tenants",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    trade_name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    document = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: true),
                    phone = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: true),
                    email = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    street = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    complement = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    district = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    city = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    state = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    zip_code = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    logo_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    timezone = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    slug = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    public_token_version = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenants", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "app_users",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    email = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    password_hash = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    role = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    phone = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: true),
                    avatar_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    specialties = table.Column<string[]>(type: "text[]", nullable: true),
                    default_commission_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    calendar_color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    notify_by_whats_app = table.Column<bool>(type: "boolean", nullable: false),
                    invite_token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    invite_expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    password_reset_token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    password_reset_expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    last_login_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    preferences_json = table.Column<string>(type: "jsonb", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_app_users", x => x.id);
                    table.ForeignKey(
                        name: "FK_app_users_branches_branch_id",
                        column: x => x.branch_id,
                        principalSchema: "auto",
                        principalTable: "branches",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "tenant_settings",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    stock_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    finance_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    commission_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    survey_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    radar_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    multi_branch_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    quote_validity_days = table.Column<int>(type: "integer", nullable: false),
                    quote_reminder_hours = table.Column<int>(type: "integer", nullable: true),
                    default_warranty_days = table.Column<int>(type: "integer", nullable: false),
                    default_warranty_km = table.Column<int>(type: "integer", nullable: false),
                    require_check_in_photos = table.Column<bool>(type: "boolean", nullable: false),
                    min_check_in_photos = table.Column<int>(type: "integer", nullable: false),
                    require_full_check_in = table.Column<bool>(type: "boolean", nullable: false),
                    require_checklist_on_ready = table.Column<bool>(type: "boolean", nullable: false),
                    require_after_photo_on_ready = table.Column<bool>(type: "boolean", nullable: false),
                    ready_not_collected_whats_app_hours = table.Column<int>(type: "integer", nullable: false),
                    default_daily_km = table.Column<int>(type: "integer", nullable: false),
                    maintenance_due_soon_days = table.Column<int>(type: "integer", nullable: false),
                    maintenance_due_soon_km = table.Column<int>(type: "integer", nullable: false),
                    maintenance_reminder_days_before = table.Column<int>(type: "integer", nullable: false),
                    send_window_start = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    send_window_end = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    reactive_window_end = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    team_window_start = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    team_window_end = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    marketing_max_per_customer_per_week = table.Column<int>(type: "integer", nullable: false),
                    mechanic_can_send_quote = table.Column<bool>(type: "boolean", nullable: false),
                    mechanic_can_deliver = table.Column<bool>(type: "boolean", nullable: false),
                    mechanic_sees_customer_phone = table.Column<bool>(type: "boolean", nullable: false),
                    delivery_term_text = table.Column<string>(type: "text", nullable: false),
                    check_in_term_text = table.Column<string>(type: "text", nullable: false),
                    complaint_chips_json = table.Column<string>(type: "jsonb", nullable: true),
                    radar_daily_limit = table.Column<int>(type: "integer", nullable: false),
                    radar_batch_hour = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    radar_suggestion_ttl_days = table.Column<int>(type: "integer", nullable: false),
                    radar_vehicle_cooldown_days = table.Column<int>(type: "integer", nullable: false),
                    radar_customer_cooldown_days = table.Column<int>(type: "integer", nullable: false),
                    radar_reentry_after_expire_days = table.Column<int>(type: "integer", nullable: false),
                    radar_default_queue_role = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    radar_contact_no_reply_hours = table.Column<int>(type: "integer", nullable: false),
                    radar_contact_auto_cancel_days = table.Column<int>(type: "integer", nullable: false),
                    google_review_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    default_hourly_rate = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    max_discount_percent_without_approval = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    deposit_percent_for_parts = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    stale_os_hours = table.Column<int>(type: "integer", nullable: false),
                    daily_summary_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    daily_summary_hour = table.Column<int>(type: "integer", nullable: false),
                    weekly_summary_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    promised_at_overdue_grace_minutes = table.Column<int>(type: "integer", nullable: false),
                    survey_delay_hours = table.Column<int>(type: "integer", nullable: false),
                    follow_up_delay_days = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_settings", x => x.id);
                    table.ForeignKey(
                        name: "FK_tenant_settings_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "auto",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "refresh_tokens",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_by_ip = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                    replaced_by_token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_refresh_tokens", x => x.id);
                    table.ForeignKey(
                        name: "FK_refresh_tokens_app_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "auto",
                        principalTable: "app_users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_activity_logs_tenant_id_actor_id_at",
                schema: "auto",
                table: "activity_logs",
                columns: new[] { "tenant_id", "actor_id", "at" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "IX_activity_logs_tenant_id_entity_type_entity_id_at",
                schema: "auto",
                table: "activity_logs",
                columns: new[] { "tenant_id", "entity_type", "entity_id", "at" },
                descending: new[] { false, false, false, true });

            migrationBuilder.CreateIndex(
                name: "IX_app_users_branch_id",
                schema: "auto",
                table: "app_users",
                column: "branch_id");

            migrationBuilder.CreateIndex(
                name: "IX_app_users_invite_token_hash",
                schema: "auto",
                table: "app_users",
                column: "invite_token_hash");

            migrationBuilder.CreateIndex(
                name: "IX_app_users_password_reset_token_hash",
                schema: "auto",
                table: "app_users",
                column: "password_reset_token_hash");

            migrationBuilder.CreateIndex(
                name: "IX_app_users_tenant_id_email",
                schema: "auto",
                table: "app_users",
                columns: new[] { "tenant_id", "email" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_branches_tenant_id_is_default",
                schema: "auto",
                table: "branches",
                columns: new[] { "tenant_id", "is_default" });

            migrationBuilder.CreateIndex(
                name: "IX_number_sequences_tenant_id_key",
                schema: "auto",
                table: "number_sequences",
                columns: new[] { "tenant_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_refresh_tokens_token_hash",
                schema: "auto",
                table: "refresh_tokens",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_refresh_tokens_user_id_revoked_at",
                schema: "auto",
                table: "refresh_tokens",
                columns: new[] { "user_id", "revoked_at" });

            migrationBuilder.CreateIndex(
                name: "IX_tenant_settings_tenant_id",
                schema: "auto",
                table: "tenant_settings",
                column: "tenant_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_tenants_slug",
                schema: "auto",
                table: "tenants",
                column: "slug",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "activity_logs",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "number_sequences",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "refresh_tokens",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "tenant_settings",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "app_users",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "tenants",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "branches",
                schema: "auto");
        }
    }
}
