using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MareAuto.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class Onda2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "appointments",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    vehicle_id = table.Column<Guid>(type: "uuid", nullable: true),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    contact_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    contact_phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    bay_id = table.Column<Guid>(type: "uuid", nullable: true),
                    mechanic_id = table.Column<Guid>(type: "uuid", nullable: true),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    start_time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    end_time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    service_catalog_item_ids = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    estimated_minutes = table.Column<int>(type: "integer", nullable: false),
                    source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    notes = table.Column<string>(type: "text", nullable: true),
                    confirmed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    reminder_sent_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    arrived_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    cancel_reason = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_appointments", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "bays",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bays", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "satisfaction_surveys",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mechanic_id = table.Column<Guid>(type: "uuid", nullable: true),
                    public_token_version = table.Column<int>(type: "integer", nullable: false),
                    sent_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    answered_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    score = table.Column<short>(type: "smallint", nullable: true),
                    comment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    sentiment = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    themes = table.Column<string[]>(type: "text[]", nullable: true),
                    follow_up_required = table.Column<bool>(type: "boolean", nullable: false),
                    follow_up_done_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    follow_up_notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    review_link_shown_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_satisfaction_surveys", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "schedule_blocks",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    bay_id = table.Column<Guid>(type: "uuid", nullable: true),
                    mechanic_id = table.Column<Guid>(type: "uuid", nullable: true),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    start_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    end_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    recurrence_rule = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_schedule_blocks", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "service_orders",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vehicle_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    origin = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    priority = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    customer_waiting = table.Column<bool>(type: "boolean", nullable: false),
                    lead_mechanic_id = table.Column<Guid>(type: "uuid", nullable: true),
                    bay_id = table.Column<Guid>(type: "uuid", nullable: true),
                    appointment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    radar_suggestion_id = table.Column<Guid>(type: "uuid", nullable: true),
                    queue_role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    assigned_agent_id = table.Column<Guid>(type: "uuid", nullable: true),
                    warranty_of_service_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    customer_complaint = table.Column<string>(type: "text", nullable: false),
                    diagnosis = table.Column<string>(type: "text", nullable: true),
                    diagnosis_json = table.Column<string>(type: "jsonb", nullable: true),
                    dtc_codes = table.Column<string[]>(type: "text[]", nullable: true),
                    internal_notes = table.Column<string>(type: "text", nullable: true),
                    mileage_in = table.Column<int>(type: "integer", nullable: true),
                    mileage_out = table.Column<int>(type: "integer", nullable: true),
                    fuel_level_in = table.Column<short>(type: "smallint", nullable: true),
                    items_left_in_vehicle = table.Column<string>(type: "text", nullable: true),
                    check_in_incomplete = table.Column<bool>(type: "boolean", nullable: false),
                    checked_in_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    promised_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ready_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    delivered_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    cancelled_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    cancel_reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    has_pending_quote = table.Column<bool>(type: "boolean", nullable: false),
                    customer_replied_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    labor_total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    parts_total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    fees_total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    third_party_total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    discount_total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    paid_total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    payment_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    public_token_version = table.Column<int>(type: "integer", nullable: false),
                    delivery_term_text = table.Column<string>(type: "text", nullable: true),
                    fiscal_document_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fiscal_document_number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    fiscal_document_issued_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    fiscal_document_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    delivery_draft_json = table.Column<string>(type: "jsonb", nullable: true),
                    delivery_signature_requested_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    last_status_change_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    search_text = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_service_orders", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "working_hours",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    day_of_week = table.Column<int>(type: "integer", nullable: false),
                    opens_at = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    closes_at = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    break_start = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    break_end = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    is_closed = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_working_hours", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "acceptance_records",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quote_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    signer_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    signer_document = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: true),
                    relationship = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    witness_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    decision_channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    ip = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                    user_agent = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    document_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    term_text_snapshot = table.Column<string>(type: "text", nullable: true),
                    signature_attachment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    evidence_attachment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    marketing_consent_granted = table.Column<bool>(type: "boolean", nullable: true),
                    accepted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_acceptance_records", x => x.id);
                    table.ForeignKey(
                        name: "FK_acceptance_records_service_orders_service_order_id",
                        column: x => x.service_order_id,
                        principalSchema: "auto",
                        principalTable: "service_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "attachments",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    entity_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    entity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quote_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    checklist_result_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    stage = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    slot = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    file_name = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                    content_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false),
                    storage_key = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    url = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: true),
                    thumbnail_url = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: true),
                    caption = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    visible_to_customer = table.Column<bool>(type: "boolean", nullable: false),
                    upload_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    taken_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    uploaded_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_attachments", x => x.id);
                    table.ForeignKey(
                        name: "FK_attachments_service_orders_service_order_id",
                        column: x => x.service_order_id,
                        principalSchema: "auto",
                        principalTable: "service_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "checkin_inspections",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mileage = table.Column<int>(type: "integer", nullable: false),
                    fuel_level = table.Column<short>(type: "smallint", nullable: false),
                    general_notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    performed_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    performed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    customer_present = table.Column<bool>(type: "boolean", nullable: false),
                    completed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_checkin_inspections", x => x.id);
                    table.ForeignKey(
                        name: "FK_checkin_inspections_service_orders_service_order_id",
                        column: x => x.service_order_id,
                        principalSchema: "auto",
                        principalTable: "service_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "contact_attempts",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    result = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    next_attempt_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_contact_attempts", x => x.id);
                    table.ForeignKey(
                        name: "FK_contact_attempts_service_orders_service_order_id",
                        column: x => x.service_order_id,
                        principalSchema: "auto",
                        principalTable: "service_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "service_order_notes",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: true),
                    author_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    body = table.Column<string>(type: "text", nullable: false),
                    visibility = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_service_order_notes", x => x.id);
                    table.ForeignKey(
                        name: "FK_service_order_notes_service_orders_service_order_id",
                        column: x => x.service_order_id,
                        principalSchema: "auto",
                        principalTable: "service_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "service_order_status_history",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    to_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_service_order_status_history", x => x.id);
                    table.ForeignKey(
                        name: "FK_service_order_status_history_service_orders_service_order_id",
                        column: x => x.service_order_id,
                        principalSchema: "auto",
                        principalTable: "service_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "vehicle_damages",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    inspection_id = table.Column<Guid>(type: "uuid", nullable: false),
                    zone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    damage_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    severity = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    pre_existing = table.Column<bool>(type: "boolean", nullable: false),
                    attachment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vehicle_damages", x => x.id);
                    table.ForeignKey(
                        name: "FK_vehicle_damages_checkin_inspections_inspection_id",
                        column: x => x.inspection_id,
                        principalSchema: "auto",
                        principalTable: "checkin_inspections",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_acceptance_records_service_order_id",
                schema: "auto",
                table: "acceptance_records",
                column: "service_order_id");

            migrationBuilder.CreateIndex(
                name: "IX_acceptance_records_tenant_id_service_order_id_kind",
                schema: "auto",
                table: "acceptance_records",
                columns: new[] { "tenant_id", "service_order_id", "kind" });

            migrationBuilder.CreateIndex(
                name: "IX_appointments_tenant_id_date_bay_id",
                schema: "auto",
                table: "appointments",
                columns: new[] { "tenant_id", "date", "bay_id" });

            migrationBuilder.CreateIndex(
                name: "IX_appointments_tenant_id_date_mechanic_id",
                schema: "auto",
                table: "appointments",
                columns: new[] { "tenant_id", "date", "mechanic_id" });

            migrationBuilder.CreateIndex(
                name: "IX_appointments_tenant_id_service_order_id",
                schema: "auto",
                table: "appointments",
                columns: new[] { "tenant_id", "service_order_id" });

            migrationBuilder.CreateIndex(
                name: "IX_appointments_tenant_id_vehicle_id_date",
                schema: "auto",
                table: "appointments",
                columns: new[] { "tenant_id", "vehicle_id", "date" });

            migrationBuilder.CreateIndex(
                name: "IX_attachments_service_order_id",
                schema: "auto",
                table: "attachments",
                column: "service_order_id");

            migrationBuilder.CreateIndex(
                name: "IX_attachments_tenant_id_entity_type_entity_id",
                schema: "auto",
                table: "attachments",
                columns: new[] { "tenant_id", "entity_type", "entity_id" });

            migrationBuilder.CreateIndex(
                name: "IX_attachments_tenant_id_quote_item_id",
                schema: "auto",
                table: "attachments",
                columns: new[] { "tenant_id", "quote_item_id" });

            migrationBuilder.CreateIndex(
                name: "IX_attachments_tenant_id_service_order_id",
                schema: "auto",
                table: "attachments",
                columns: new[] { "tenant_id", "service_order_id" });

            migrationBuilder.CreateIndex(
                name: "IX_bays_tenant_id_branch_id_name",
                schema: "auto",
                table: "bays",
                columns: new[] { "tenant_id", "branch_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_bays_tenant_id_is_active_sort_order",
                schema: "auto",
                table: "bays",
                columns: new[] { "tenant_id", "is_active", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "IX_checkin_inspections_service_order_id",
                schema: "auto",
                table: "checkin_inspections",
                column: "service_order_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_checkin_inspections_tenant_os",
                schema: "auto",
                table: "checkin_inspections",
                columns: new[] { "tenant_id", "service_order_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_contact_attempts_service_order_id",
                schema: "auto",
                table: "contact_attempts",
                column: "service_order_id");

            migrationBuilder.CreateIndex(
                name: "IX_contact_attempts_tenant_id_next_attempt_at",
                schema: "auto",
                table: "contact_attempts",
                columns: new[] { "tenant_id", "next_attempt_at" });

            migrationBuilder.CreateIndex(
                name: "IX_contact_attempts_tenant_id_service_order_id",
                schema: "auto",
                table: "contact_attempts",
                columns: new[] { "tenant_id", "service_order_id" });

            migrationBuilder.CreateIndex(
                name: "IX_satisfaction_surveys_tenant_id_answered_at",
                schema: "auto",
                table: "satisfaction_surveys",
                columns: new[] { "tenant_id", "answered_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_satisfaction_surveys_tenant_id_customer_id",
                schema: "auto",
                table: "satisfaction_surveys",
                columns: new[] { "tenant_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_satisfaction_surveys_tenant_id_follow_up_required",
                schema: "auto",
                table: "satisfaction_surveys",
                columns: new[] { "tenant_id", "follow_up_required" });

            migrationBuilder.CreateIndex(
                name: "IX_satisfaction_surveys_tenant_id_mechanic_id",
                schema: "auto",
                table: "satisfaction_surveys",
                columns: new[] { "tenant_id", "mechanic_id" });

            migrationBuilder.CreateIndex(
                name: "IX_satisfaction_surveys_tenant_id_sent_at",
                schema: "auto",
                table: "satisfaction_surveys",
                columns: new[] { "tenant_id", "sent_at" });

            migrationBuilder.CreateIndex(
                name: "IX_satisfaction_surveys_tenant_id_service_order_id",
                schema: "auto",
                table: "satisfaction_surveys",
                columns: new[] { "tenant_id", "service_order_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_schedule_blocks_tenant_id_bay_id",
                schema: "auto",
                table: "schedule_blocks",
                columns: new[] { "tenant_id", "bay_id" });

            migrationBuilder.CreateIndex(
                name: "IX_schedule_blocks_tenant_id_mechanic_id",
                schema: "auto",
                table: "schedule_blocks",
                columns: new[] { "tenant_id", "mechanic_id" });

            migrationBuilder.CreateIndex(
                name: "IX_schedule_blocks_tenant_id_recurrence_rule",
                schema: "auto",
                table: "schedule_blocks",
                columns: new[] { "tenant_id", "recurrence_rule" });

            migrationBuilder.CreateIndex(
                name: "IX_schedule_blocks_tenant_id_start_at_end_at",
                schema: "auto",
                table: "schedule_blocks",
                columns: new[] { "tenant_id", "start_at", "end_at" });

            migrationBuilder.CreateIndex(
                name: "IX_service_order_notes_service_order_id",
                schema: "auto",
                table: "service_order_notes",
                column: "service_order_id");

            migrationBuilder.CreateIndex(
                name: "IX_service_order_notes_tenant_id_service_order_id",
                schema: "auto",
                table: "service_order_notes",
                columns: new[] { "tenant_id", "service_order_id" });

            migrationBuilder.CreateIndex(
                name: "IX_service_order_status_history_service_order_id",
                schema: "auto",
                table: "service_order_status_history",
                column: "service_order_id");

            migrationBuilder.CreateIndex(
                name: "IX_service_order_status_history_tenant_id_service_order_id_at",
                schema: "auto",
                table: "service_order_status_history",
                columns: new[] { "tenant_id", "service_order_id", "at" });

            migrationBuilder.CreateIndex(
                name: "IX_service_orders_search_text",
                schema: "auto",
                table: "service_orders",
                column: "search_text");

            migrationBuilder.CreateIndex(
                name: "IX_service_orders_tenant_id_customer_id",
                schema: "auto",
                table: "service_orders",
                columns: new[] { "tenant_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_service_orders_tenant_id_delivered_at",
                schema: "auto",
                table: "service_orders",
                columns: new[] { "tenant_id", "delivered_at" });

            migrationBuilder.CreateIndex(
                name: "IX_service_orders_tenant_id_last_status_change_at",
                schema: "auto",
                table: "service_orders",
                columns: new[] { "tenant_id", "last_status_change_at" });

            migrationBuilder.CreateIndex(
                name: "IX_service_orders_tenant_id_lead_mechanic_id",
                schema: "auto",
                table: "service_orders",
                columns: new[] { "tenant_id", "lead_mechanic_id" });

            migrationBuilder.CreateIndex(
                name: "IX_service_orders_tenant_id_promised_at",
                schema: "auto",
                table: "service_orders",
                columns: new[] { "tenant_id", "promised_at" });

            migrationBuilder.CreateIndex(
                name: "IX_service_orders_tenant_id_status",
                schema: "auto",
                table: "service_orders",
                columns: new[] { "tenant_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_service_orders_tenant_id_vehicle_id",
                schema: "auto",
                table: "service_orders",
                columns: new[] { "tenant_id", "vehicle_id" });

            migrationBuilder.CreateIndex(
                name: "ux_service_orders_tenant_number",
                schema: "auto",
                table: "service_orders",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_vehicle_damages_inspection_id",
                schema: "auto",
                table: "vehicle_damages",
                column: "inspection_id");

            migrationBuilder.CreateIndex(
                name: "IX_vehicle_damages_tenant_id_inspection_id",
                schema: "auto",
                table: "vehicle_damages",
                columns: new[] { "tenant_id", "inspection_id" });

            migrationBuilder.CreateIndex(
                name: "IX_working_hours_tenant_id_branch_id_day_of_week",
                schema: "auto",
                table: "working_hours",
                columns: new[] { "tenant_id", "branch_id", "day_of_week" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "acceptance_records",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "appointments",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "attachments",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "bays",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "contact_attempts",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "satisfaction_surveys",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "schedule_blocks",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "service_order_notes",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "service_order_status_history",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "vehicle_damages",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "working_hours",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "checkin_inspections",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "service_orders",
                schema: "auto");
        }
    }
}
