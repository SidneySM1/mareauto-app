using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MareAuto.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class Modulos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ai_call_logs",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    use_case = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    model = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    prompt_tokens = table.Column<int>(type: "integer", nullable: false),
                    completion_tokens = table.Column<int>(type: "integer", nullable: false),
                    total_tokens = table.Column<int>(type: "integer", nullable: false),
                    duration_ms = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    error_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    entity_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    entity_id = table.Column<Guid>(type: "uuid", nullable: true),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_call_logs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "customers",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    trade_name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    document = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: true),
                    phone = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: false),
                    phone2 = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: true),
                    phone_is_whats_app = table.Column<bool>(type: "boolean", nullable: false),
                    email = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    birth_date = table.Column<DateOnly>(type: "date", nullable: true),
                    street = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    complement = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    district = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    city = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    state = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    zip_code = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    notes = table.Column<string>(type: "text", nullable: true),
                    tags = table.Column<string[]>(type: "text[]", nullable: true),
                    source = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    referred_by_customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    preferred_channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    default_discount_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    whats_app_transactional_allowed = table.Column<bool>(type: "boolean", nullable: false),
                    whats_app_marketing_allowed = table.Column<bool>(type: "boolean", nullable: false),
                    last_visit_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    public_token_version = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    search_text = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customers", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "inbound_messages",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    text = table.Column<string>(type: "text", nullable: true),
                    received_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    raw_json = table.Column<string>(type: "jsonb", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    matched_service_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    matched_radar_suggestion_id = table.Column<Guid>(type: "uuid", nullable: true),
                    interpretation = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    processed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inbound_messages", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "integration_settings",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    config_json = table.Column<string>(type: "jsonb", nullable: false),
                    secrets_encrypted = table.Column<string>(type: "text", nullable: true),
                    secret_hints = table.Column<string>(type: "jsonb", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status_detail = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    last_checked_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    paired_number = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: true),
                    unavailable_until = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    updated_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    last_alert_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    offline_since = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_integration_settings", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "kits",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    description = table.Column<string>(type: "text", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    search_text = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_kits", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "maintenance_schedules",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    brand = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    model_family = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    year_from = table.Column<int>(type: "integer", nullable: true),
                    year_to = table.Column<int>(type: "integer", nullable: true),
                    source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    items_json = table.Column<string>(type: "jsonb", nullable: false),
                    ai_call_log_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_maintenance_schedules", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "maintenance_types",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    default_interval_km = table.Column<int>(type: "integer", nullable: true),
                    default_interval_months = table.Column<int>(type: "integer", nullable: true),
                    criticality = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    applies_to_fuel = table.Column<string[]>(type: "text[]", nullable: true),
                    requires_timing_belt = table.Column<bool>(type: "boolean", nullable: false),
                    is_system_default = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_maintenance_types", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "message_templates",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    audience = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    subject = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    body = table.Column<string>(type: "text", nullable: false),
                    is_system_default = table.Column<bool>(type: "boolean", nullable: false),
                    updated_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_message_templates", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "notification_rules",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    channels = table.Column<string[]>(type: "text[]", nullable: false),
                    roles = table.Column<string[]>(type: "text[]", nullable: false),
                    fallback_roles = table.Column<string[]>(type: "text[]", nullable: true),
                    group_jid = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    window_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    dedupe_window_minutes = table.Column<int>(type: "integer", nullable: true),
                    coalesce_minutes = table.Column<int>(type: "integer", nullable: false),
                    is_marketing = table.Column<bool>(type: "boolean", nullable: false),
                    severity = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    is_system_default = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notification_rules", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "notifications",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    body = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    severity = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    entity_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    entity_id = table.Column<Guid>(type: "uuid", nullable: true),
                    link = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    dedupe_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    read_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notifications", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    destination = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    body = table.Column<string>(type: "text", nullable: false),
                    media_url = table.Column<string>(type: "text", nullable: true),
                    media_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    media_name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    event_key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    entity_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    entity_id = table.Column<Guid>(type: "uuid", nullable: true),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    template_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_marketing = table.Column<bool>(type: "boolean", nullable: false),
                    dedupe_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    scheduled_for = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    suppressed_reason = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    next_attempt_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    last_error = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    provider_message_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    sent_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    idempotency_key = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outbox_messages", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "service_catalog_items",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    synonyms = table.Column<string[]>(type: "text[]", nullable: false),
                    description = table.Column<string>(type: "text", nullable: true),
                    category = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    standard_minutes = table.Column<int>(type: "integer", nullable: false),
                    price_type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    price = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    hourly_rate = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    warranty_days = table.Column<int>(type: "integer", nullable: true),
                    warranty_km = table.Column<int>(type: "integer", nullable: true),
                    maintenance_type_id = table.Column<Guid>(type: "uuid", nullable: true),
                    commission_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    usage_count = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    search_text = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_service_catalog_items", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "suppliers",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    document = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: true),
                    phone = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: true),
                    email = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    contact_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    lead_time_days = table.Column<int>(type: "integer", nullable: true),
                    notes = table.Column<string>(type: "text", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    search_text = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_suppliers", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "user_notification_preferences",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    in_app = table.Column<bool>(type: "boolean", nullable: false),
                    whats_app = table.Column<bool>(type: "boolean", nullable: false),
                    quiet_start = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    quiet_end = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_notification_preferences", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "vehicle_lookup_cache",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    plate = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    provider = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    result_json = table.Column<string>(type: "jsonb", nullable: false),
                    raw_json = table.Column<string>(type: "jsonb", nullable: false),
                    fetched_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vehicle_lookup_cache", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "vehicle_model_images",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    brand = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    model_family = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    source_url = table.Column<string>(type: "character varying(800)", maxLength: 800, nullable: true),
                    source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    storage_key = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    content_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    width = table.Column<int>(type: "integer", nullable: true),
                    height = table.Column<int>(type: "integer", nullable: true),
                    fetched_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vehicle_model_images", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "vehicles",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    plate = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    plate_format = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    vin = table.Column<string>(type: "character varying(17)", maxLength: 17, nullable: true),
                    renavam = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    category = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    brand = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    model = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    model_family = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    version = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    model_year = table.Column<int>(type: "integer", nullable: true),
                    manufacture_year = table.Column<int>(type: "integer", nullable: true),
                    color = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    fuel_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    transmission = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    engine_info = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    has_timing_belt = table.Column<bool>(type: "boolean", nullable: true),
                    current_mileage = table.Column<int>(type: "integer", nullable: false),
                    mileage_updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    average_daily_km = table.Column<decimal>(type: "numeric(6,1)", precision: 6, scale: 1, nullable: true),
                    fipe_brand_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    fipe_model_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    fipe_year_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    fipe_code = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: true),
                    fipe_value = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    fipe_reference_month = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    preview_image_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    preview_image_overridden = table.Column<bool>(type: "boolean", nullable: false),
                    brand_logo_url = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    radar_excluded = table.Column<bool>(type: "boolean", nullable: false),
                    radar_excluded_reason = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    notes = table.Column<string>(type: "text", nullable: true),
                    search_text = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vehicles", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "customer_consents",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    purpose = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    granted = table.Column<bool>(type: "boolean", nullable: false),
                    source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    evidence_text = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    acceptance_record_id = table.Column<Guid>(type: "uuid", nullable: true),
                    captured_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    ip = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customer_consents", x => x.id);
                    table.ForeignKey(
                        name: "FK_customer_consents_customers_customer_id",
                        column: x => x.customer_id,
                        principalSchema: "auto",
                        principalTable: "customers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "customer_contacts",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    role_label = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    phone = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: false),
                    email = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    receives_messages = table.Column<bool>(type: "boolean", nullable: false),
                    is_primary = table.Column<bool>(type: "boolean", nullable: false),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customer_contacts", x => x.id);
                    table.ForeignKey(
                        name: "FK_customer_contacts_customers_customer_id",
                        column: x => x.customer_id,
                        principalSchema: "auto",
                        principalTable: "customers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "maintenance_plans",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    vehicle_id = table.Column<Guid>(type: "uuid", nullable: false),
                    maintenance_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                    interval_km = table.Column<int>(type: "integer", nullable: true),
                    interval_months = table.Column<int>(type: "integer", nullable: true),
                    last_done_at = table.Column<DateOnly>(type: "date", nullable: true),
                    last_done_km = table.Column<int>(type: "integer", nullable: true),
                    last_source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    next_due_km = table.Column<int>(type: "integer", nullable: true),
                    next_due_at = table.Column<DateOnly>(type: "date", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status_computed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    snoozed_until = table.Column<DateOnly>(type: "date", nullable: true),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_maintenance_plans", x => x.id);
                    table.ForeignKey(
                        name: "FK_maintenance_plans_maintenance_types_maintenance_type_id",
                        column: x => x.maintenance_type_id,
                        principalSchema: "auto",
                        principalTable: "maintenance_types",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "maintenance_records",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    vehicle_id = table.Column<Guid>(type: "uuid", nullable: false),
                    maintenance_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                    performed_at = table.Column<DateOnly>(type: "date", nullable: false),
                    mileage = table.Column<int>(type: "integer", nullable: true),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quote_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    performed_by = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    recorded_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_maintenance_records", x => x.id);
                    table.ForeignKey(
                        name: "FK_maintenance_records_maintenance_types_maintenance_type_id",
                        column: x => x.maintenance_type_id,
                        principalSchema: "auto",
                        principalTable: "maintenance_types",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "parts",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sku = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    synonyms = table.Column<string[]>(type: "text[]", nullable: false),
                    description = table.Column<string>(type: "text", nullable: true),
                    manufacturer = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    manufacturer_code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    barcode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    unit = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    cost_price = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    sale_price = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    markup_percent = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: true),
                    application = table.Column<string>(type: "text", nullable: true),
                    warranty_days = table.Column<int>(type: "integer", nullable: true),
                    stock_quantity = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    reserved_quantity = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    average_cost = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    min_stock_quantity = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    location = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    preferred_supplier_id = table.Column<Guid>(type: "uuid", nullable: true),
                    usage_count = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    search_text = table.Column<string>(type: "character varying(800)", maxLength: 800, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_parts", x => x.id);
                    table.ForeignKey(
                        name: "FK_parts_suppliers_preferred_supplier_id",
                        column: x => x.preferred_supplier_id,
                        principalSchema: "auto",
                        principalTable: "suppliers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "vehicle_mileage_logs",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    vehicle_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mileage = table.Column<int>(type: "integer", nullable: false),
                    recorded_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    recorded_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_correction = table.Column<bool>(type: "boolean", nullable: false),
                    correction_reason = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vehicle_mileage_logs", x => x.id);
                    table.ForeignKey(
                        name: "FK_vehicle_mileage_logs_vehicles_vehicle_id",
                        column: x => x.vehicle_id,
                        principalSchema: "auto",
                        principalTable: "vehicles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "kit_items",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_catalog_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    part_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(10,3)", precision: 10, scale: 3, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_kit_items", x => x.id);
                    table.ForeignKey(
                        name: "FK_kit_items_kits_kit_id",
                        column: x => x.kit_id,
                        principalSchema: "auto",
                        principalTable: "kits",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_kit_items_parts_part_id",
                        column: x => x.part_id,
                        principalSchema: "auto",
                        principalTable: "parts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_kit_items_service_catalog_items_service_catalog_item_id",
                        column: x => x.service_catalog_item_id,
                        principalSchema: "auto",
                        principalTable: "service_catalog_items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ai_call_logs_tenant_id_created_at",
                schema: "auto",
                table: "ai_call_logs",
                columns: new[] { "tenant_id", "created_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_customer_consents_customer_id",
                schema: "auto",
                table: "customer_consents",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "IX_customer_consents_tenant_id_customer_id_channel_purpose_cre~",
                schema: "auto",
                table: "customer_consents",
                columns: new[] { "tenant_id", "customer_id", "channel", "purpose", "created_at" },
                descending: new[] { false, false, false, false, true });

            migrationBuilder.CreateIndex(
                name: "IX_customer_contacts_customer_id",
                schema: "auto",
                table: "customer_contacts",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "IX_customer_contacts_tenant_id_customer_id",
                schema: "auto",
                table: "customer_contacts",
                columns: new[] { "tenant_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_contacts_tenant_id_phone",
                schema: "auto",
                table: "customer_contacts",
                columns: new[] { "tenant_id", "phone" });

            migrationBuilder.CreateIndex(
                name: "IX_customers_tenant_id_birth_date",
                schema: "auto",
                table: "customers",
                columns: new[] { "tenant_id", "birth_date" });

            migrationBuilder.CreateIndex(
                name: "IX_customers_tenant_id_phone",
                schema: "auto",
                table: "customers",
                columns: new[] { "tenant_id", "phone" });

            migrationBuilder.CreateIndex(
                name: "IX_customers_tenant_id_search_text",
                schema: "auto",
                table: "customers",
                columns: new[] { "tenant_id", "search_text" });

            migrationBuilder.CreateIndex(
                name: "ux_customers_tenant_document",
                schema: "auto",
                table: "customers",
                columns: new[] { "tenant_id", "document" },
                unique: true,
                filter: "document IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_inbound_messages_tenant_id_from_number_received_at",
                schema: "auto",
                table: "inbound_messages",
                columns: new[] { "tenant_id", "from_number", "received_at" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "IX_integration_settings_tenant_id_provider",
                schema: "auto",
                table: "integration_settings",
                columns: new[] { "tenant_id", "provider" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_kit_items_kit_id",
                schema: "auto",
                table: "kit_items",
                column: "kit_id");

            migrationBuilder.CreateIndex(
                name: "IX_kit_items_part_id",
                schema: "auto",
                table: "kit_items",
                column: "part_id");

            migrationBuilder.CreateIndex(
                name: "IX_kit_items_service_catalog_item_id",
                schema: "auto",
                table: "kit_items",
                column: "service_catalog_item_id");

            migrationBuilder.CreateIndex(
                name: "IX_kit_items_tenant_id_kit_id",
                schema: "auto",
                table: "kit_items",
                columns: new[] { "tenant_id", "kit_id" });

            migrationBuilder.CreateIndex(
                name: "IX_kits_search_text",
                schema: "auto",
                table: "kits",
                column: "search_text");

            migrationBuilder.CreateIndex(
                name: "IX_kits_tenant_id_code",
                schema: "auto",
                table: "kits",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_kits_tenant_id_is_active_name",
                schema: "auto",
                table: "kits",
                columns: new[] { "tenant_id", "is_active", "name" });

            migrationBuilder.CreateIndex(
                name: "IX_maintenance_plans_maintenance_type_id",
                schema: "auto",
                table: "maintenance_plans",
                column: "maintenance_type_id");

            migrationBuilder.CreateIndex(
                name: "IX_maintenance_plans_tenant_id_status",
                schema: "auto",
                table: "maintenance_plans",
                columns: new[] { "tenant_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_maintenance_plans_tenant_id_vehicle_id",
                schema: "auto",
                table: "maintenance_plans",
                columns: new[] { "tenant_id", "vehicle_id" });

            migrationBuilder.CreateIndex(
                name: "IX_maintenance_plans_tenant_id_vehicle_id_maintenance_type_id",
                schema: "auto",
                table: "maintenance_plans",
                columns: new[] { "tenant_id", "vehicle_id", "maintenance_type_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_maintenance_records_maintenance_type_id",
                schema: "auto",
                table: "maintenance_records",
                column: "maintenance_type_id");

            migrationBuilder.CreateIndex(
                name: "IX_maintenance_records_tenant_id_service_order_id",
                schema: "auto",
                table: "maintenance_records",
                columns: new[] { "tenant_id", "service_order_id" });

            migrationBuilder.CreateIndex(
                name: "IX_maintenance_records_tenant_id_vehicle_id_maintenance_type_id",
                schema: "auto",
                table: "maintenance_records",
                columns: new[] { "tenant_id", "vehicle_id", "maintenance_type_id" });

            migrationBuilder.CreateIndex(
                name: "IX_maintenance_records_tenant_id_vehicle_id_performed_at",
                schema: "auto",
                table: "maintenance_records",
                columns: new[] { "tenant_id", "vehicle_id", "performed_at" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "IX_maintenance_schedules_brand_model_family_year_from_year_to",
                schema: "auto",
                table: "maintenance_schedules",
                columns: new[] { "brand", "model_family", "year_from", "year_to" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_maintenance_types_tenant_id_code",
                schema: "auto",
                table: "maintenance_types",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_maintenance_types_tenant_id_is_active_sort_order",
                schema: "auto",
                table: "maintenance_types",
                columns: new[] { "tenant_id", "is_active", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "IX_message_templates_tenant_id_event_key_channel_audience",
                schema: "auto",
                table: "message_templates",
                columns: new[] { "tenant_id", "event_key", "channel", "audience" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_notification_rules_tenant_id_event_key",
                schema: "auto",
                table: "notification_rules",
                columns: new[] { "tenant_id", "event_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_notifications_tenant_id_user_id_dedupe_key",
                schema: "auto",
                table: "notifications",
                columns: new[] { "tenant_id", "user_id", "dedupe_key" },
                unique: true,
                filter: "read_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_notifications_tenant_id_user_id_read_at_created_at",
                schema: "auto",
                table: "notifications",
                columns: new[] { "tenant_id", "user_id", "read_at", "created_at" },
                descending: new[] { false, false, false, true });

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_tenant_id_customer_id_created_at",
                schema: "auto",
                table: "outbox_messages",
                columns: new[] { "tenant_id", "customer_id", "created_at" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_tenant_id_dedupe_key_created_at",
                schema: "auto",
                table: "outbox_messages",
                columns: new[] { "tenant_id", "dedupe_key", "created_at" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_tenant_id_entity_type_entity_id",
                schema: "auto",
                table: "outbox_messages",
                columns: new[] { "tenant_id", "entity_type", "entity_id" });

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_tenant_id_idempotency_key",
                schema: "auto",
                table: "outbox_messages",
                columns: new[] { "tenant_id", "idempotency_key" },
                unique: true,
                filter: "idempotency_key IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_tenant_id_status_scheduled_for",
                schema: "auto",
                table: "outbox_messages",
                columns: new[] { "tenant_id", "status", "scheduled_for" });

            migrationBuilder.CreateIndex(
                name: "IX_parts_preferred_supplier_id",
                schema: "auto",
                table: "parts",
                column: "preferred_supplier_id");

            migrationBuilder.CreateIndex(
                name: "IX_parts_search_text",
                schema: "auto",
                table: "parts",
                column: "search_text");

            migrationBuilder.CreateIndex(
                name: "IX_parts_tenant_id_barcode",
                schema: "auto",
                table: "parts",
                columns: new[] { "tenant_id", "barcode" });

            migrationBuilder.CreateIndex(
                name: "IX_parts_tenant_id_is_active_name",
                schema: "auto",
                table: "parts",
                columns: new[] { "tenant_id", "is_active", "name" });

            migrationBuilder.CreateIndex(
                name: "IX_parts_tenant_id_sku",
                schema: "auto",
                table: "parts",
                columns: new[] { "tenant_id", "sku" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_service_catalog_items_search_text",
                schema: "auto",
                table: "service_catalog_items",
                column: "search_text");

            migrationBuilder.CreateIndex(
                name: "IX_service_catalog_items_tenant_id_code",
                schema: "auto",
                table: "service_catalog_items",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_service_catalog_items_tenant_id_is_active_name",
                schema: "auto",
                table: "service_catalog_items",
                columns: new[] { "tenant_id", "is_active", "name" });

            migrationBuilder.CreateIndex(
                name: "IX_service_catalog_items_tenant_id_maintenance_type_id",
                schema: "auto",
                table: "service_catalog_items",
                columns: new[] { "tenant_id", "maintenance_type_id" });

            migrationBuilder.CreateIndex(
                name: "IX_suppliers_search_text",
                schema: "auto",
                table: "suppliers",
                column: "search_text");

            migrationBuilder.CreateIndex(
                name: "IX_suppliers_tenant_id_document",
                schema: "auto",
                table: "suppliers",
                columns: new[] { "tenant_id", "document" });

            migrationBuilder.CreateIndex(
                name: "IX_suppliers_tenant_id_name",
                schema: "auto",
                table: "suppliers",
                columns: new[] { "tenant_id", "name" });

            migrationBuilder.CreateIndex(
                name: "IX_user_notification_preferences_tenant_id_user_id_event_key",
                schema: "auto",
                table: "user_notification_preferences",
                columns: new[] { "tenant_id", "user_id", "event_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_vehicle_lookup_cache_tenant_plate",
                schema: "auto",
                table: "vehicle_lookup_cache",
                columns: new[] { "tenant_id", "plate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_vehicle_mileage_logs_tenant_id_vehicle_id_recorded_at",
                schema: "auto",
                table: "vehicle_mileage_logs",
                columns: new[] { "tenant_id", "vehicle_id", "recorded_at" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "IX_vehicle_mileage_logs_vehicle_id",
                schema: "auto",
                table: "vehicle_mileage_logs",
                column: "vehicle_id");

            migrationBuilder.CreateIndex(
                name: "IX_vehicle_model_images_expires_at",
                schema: "auto",
                table: "vehicle_model_images",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "ux_vehicle_model_images_brand_family",
                schema: "auto",
                table: "vehicle_model_images",
                columns: new[] { "brand", "model_family" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_vehicles_search_text",
                schema: "auto",
                table: "vehicles",
                column: "search_text");

            migrationBuilder.CreateIndex(
                name: "IX_vehicles_tenant_id_brand_model_family",
                schema: "auto",
                table: "vehicles",
                columns: new[] { "tenant_id", "brand", "model_family" });

            migrationBuilder.CreateIndex(
                name: "IX_vehicles_tenant_id_customer_id",
                schema: "auto",
                table: "vehicles",
                columns: new[] { "tenant_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_vehicles_tenant_id_status",
                schema: "auto",
                table: "vehicles",
                columns: new[] { "tenant_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_vehicles_tenant_id_vin",
                schema: "auto",
                table: "vehicles",
                columns: new[] { "tenant_id", "vin" });

            migrationBuilder.CreateIndex(
                name: "ux_vehicles_tenant_plate_ativo",
                schema: "auto",
                table: "vehicles",
                columns: new[] { "tenant_id", "plate" },
                unique: true,
                filter: "\"plate\" IS NOT NULL AND \"status\" = 'Active'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ai_call_logs",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "customer_consents",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "customer_contacts",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "inbound_messages",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "integration_settings",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "kit_items",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "maintenance_plans",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "maintenance_records",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "maintenance_schedules",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "message_templates",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "notification_rules",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "notifications",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "user_notification_preferences",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "vehicle_lookup_cache",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "vehicle_mileage_logs",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "vehicle_model_images",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "customers",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "kits",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "parts",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "service_catalog_items",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "maintenance_types",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "vehicles",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "suppliers",
                schema: "auto");
        }
    }
}
