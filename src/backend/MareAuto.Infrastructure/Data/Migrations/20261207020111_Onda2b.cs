using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MareAuto.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class Onda2b : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "checklist_results",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    checklist_template_id = table.Column<Guid>(type: "uuid", nullable: false),
                    checklist_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    twi_ok = table.Column<bool>(type: "boolean", nullable: true),
                    pressure_psi = table.Column<short>(type: "smallint", nullable: true),
                    checked_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    checked_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    added_to_quote_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_checklist_results", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "checklist_templates",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    is_default = table.Column<bool>(type: "boolean", nullable: false),
                    is_required_on_ready = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    is_system_default = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_checklist_templates", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "commissions",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quote_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    base_amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    period = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    paid_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    closed_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    delivered_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_commissions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "part_requests",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quote_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    part_id = table.Column<Guid>(type: "uuid", nullable: true),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(10,3)", precision: 10, scale: 3, nullable: false),
                    urgency = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    expected_at = table.Column<DateOnly>(type: "date", nullable: true),
                    supplier_note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    requested_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                    handled_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    handled_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    purchase_order_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    stock_movement_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_part_requests", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "payments",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    receivable_id = table.Column<Guid>(type: "uuid", nullable: true),
                    refund_of_payment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    method = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    installments = table.Column<int>(type: "integer", nullable: false),
                    fee_percent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    fee_amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    net_amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    change_given = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    paid_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    reference = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    received_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payments", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "quotes",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    is_estimate = table.Column<bool>(type: "boolean", nullable: false),
                    current_round = table.Column<int>(type: "integer", nullable: false),
                    sent_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    sent_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    valid_until = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    decided_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    decision_channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    acceptance_record_id = table.Column<Guid>(type: "uuid", nullable: true),
                    labor_total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    parts_total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    fees_total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    third_party_total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    discount_total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    approved_total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    notes = table.Column<string>(type: "text", nullable: true),
                    reminder_sent_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    rejection_reason = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    rejection_note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_quotes", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "receivables",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    installment_number = table.Column<int>(type: "integer", nullable: false),
                    installment_count = table.Column<int>(type: "integer", nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    paid_amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    authorized_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    paid_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    reminders_sent = table.Column<int>(type: "integer", nullable: false),
                    last_reminder_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_receivables", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "reminders",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vehicle_id = table.Column<Guid>(type: "uuid", nullable: true),
                    type = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    due_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    channel = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    maintenance_plan_id = table.Column<Guid>(type: "uuid", nullable: true),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    appointment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quote_id = table.Column<Guid>(type: "uuid", nullable: true),
                    service_warranty_id = table.Column<Guid>(type: "uuid", nullable: true),
                    message = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    sent_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    outbox_message_id = table.Column<Guid>(type: "uuid", nullable: true),
                    assigned_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    dedupe_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reminders", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "service_warranties",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quote_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vehicle_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    starts_at = table.Column<DateOnly>(type: "date", nullable: false),
                    ends_at = table.Column<DateOnly>(type: "date", nullable: true),
                    start_km = table.Column<int>(type: "integer", nullable: false),
                    end_km = table.Column<int>(type: "integer", nullable: true),
                    terms = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    void_reason = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    claimed_in_service_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    expiring_notified_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_service_warranties", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "work_logs",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quote_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    started_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ended_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    minutes = table.Column<int>(type: "integer", nullable: false),
                    source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    pause_reason = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_work_logs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "checklist_items",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    template_id = table.Column<Guid>(type: "uuid", nullable: false),
                    label = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    group = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    maintenance_type_id = table.Column<Guid>(type: "uuid", nullable: true),
                    suggested_catalog_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    tire_position = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_checklist_items", x => x.id);
                    table.ForeignKey(
                        name: "FK_checklist_items_checklist_templates_template_id",
                        column: x => x.template_id,
                        principalSchema: "auto",
                        principalTable: "checklist_templates",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "quote_items",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    quote_id = table.Column<Guid>(type: "uuid", nullable: false),
                    round = table.Column<int>(type: "integer", nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    service_catalog_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    part_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kit_id = table.Column<Guid>(type: "uuid", nullable: true),
                    maintenance_type_id = table.Column<Guid>(type: "uuid", nullable: true),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    explanation = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(10,3)", precision: 10, scale: 3, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    discount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    estimated_minutes = table.Column<int>(type: "integer", nullable: true),
                    urgency = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    approval_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    approval_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    safety_rejection_confirmed = table.Column<bool>(type: "boolean", nullable: false),
                    part_sourcing = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cost_price = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    expected_return_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    assigned_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    execution_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    block_reason = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    skip_reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    completed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    warranty_days = table.Column<int>(type: "integer", nullable: true),
                    warranty_km = table.Column<int>(type: "integer", nullable: true),
                    is_covered_by_warranty = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_quote_items", x => x.id);
                    table.ForeignKey(
                        name: "FK_quote_items_quotes_quote_id",
                        column: x => x.quote_id,
                        principalSchema: "auto",
                        principalTable: "quotes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_checklist_items_template_id",
                schema: "auto",
                table: "checklist_items",
                column: "template_id");

            migrationBuilder.CreateIndex(
                name: "IX_checklist_items_tenant_id_maintenance_type_id",
                schema: "auto",
                table: "checklist_items",
                columns: new[] { "tenant_id", "maintenance_type_id" });

            migrationBuilder.CreateIndex(
                name: "IX_checklist_items_tenant_id_template_id_sort_order",
                schema: "auto",
                table: "checklist_items",
                columns: new[] { "tenant_id", "template_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "IX_checklist_results_tenant_id_service_order_id_checklist_item~",
                schema: "auto",
                table: "checklist_results",
                columns: new[] { "tenant_id", "service_order_id", "checklist_item_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_checklist_results_tenant_id_service_order_id_checklist_temp~",
                schema: "auto",
                table: "checklist_results",
                columns: new[] { "tenant_id", "service_order_id", "checklist_template_id" });

            migrationBuilder.CreateIndex(
                name: "IX_checklist_results_tenant_id_state",
                schema: "auto",
                table: "checklist_results",
                columns: new[] { "tenant_id", "state" });

            migrationBuilder.CreateIndex(
                name: "IX_checklist_templates_tenant_id_kind_is_active",
                schema: "auto",
                table: "checklist_templates",
                columns: new[] { "tenant_id", "kind", "is_active" });

            migrationBuilder.CreateIndex(
                name: "IX_checklist_templates_tenant_id_name",
                schema: "auto",
                table: "checklist_templates",
                columns: new[] { "tenant_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_commissions_tenant_id_period_status",
                schema: "auto",
                table: "commissions",
                columns: new[] { "tenant_id", "period", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_commissions_tenant_id_quote_item_id",
                schema: "auto",
                table: "commissions",
                columns: new[] { "tenant_id", "quote_item_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_commissions_tenant_id_service_order_id",
                schema: "auto",
                table: "commissions",
                columns: new[] { "tenant_id", "service_order_id" });

            migrationBuilder.CreateIndex(
                name: "IX_commissions_tenant_id_user_id_period",
                schema: "auto",
                table: "commissions",
                columns: new[] { "tenant_id", "user_id", "period" });

            migrationBuilder.CreateIndex(
                name: "IX_part_requests_tenant_id_part_id",
                schema: "auto",
                table: "part_requests",
                columns: new[] { "tenant_id", "part_id" });

            migrationBuilder.CreateIndex(
                name: "IX_part_requests_tenant_id_service_order_id_status",
                schema: "auto",
                table: "part_requests",
                columns: new[] { "tenant_id", "service_order_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_part_requests_tenant_id_status",
                schema: "auto",
                table: "part_requests",
                columns: new[] { "tenant_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_payments_tenant_id_customer_id",
                schema: "auto",
                table: "payments",
                columns: new[] { "tenant_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_payments_tenant_id_paid_at",
                schema: "auto",
                table: "payments",
                columns: new[] { "tenant_id", "paid_at" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_payments_tenant_id_receivable_id",
                schema: "auto",
                table: "payments",
                columns: new[] { "tenant_id", "receivable_id" });

            migrationBuilder.CreateIndex(
                name: "IX_payments_tenant_id_refund_of_payment_id",
                schema: "auto",
                table: "payments",
                columns: new[] { "tenant_id", "refund_of_payment_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_payments_tenant_id_service_order_id_paid_at",
                schema: "auto",
                table: "payments",
                columns: new[] { "tenant_id", "service_order_id", "paid_at" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "IX_quote_items_quote_id",
                schema: "auto",
                table: "quote_items",
                column: "quote_id");

            migrationBuilder.CreateIndex(
                name: "IX_quote_items_tenant_id_approval_status_urgency",
                schema: "auto",
                table: "quote_items",
                columns: new[] { "tenant_id", "approval_status", "urgency" });

            migrationBuilder.CreateIndex(
                name: "IX_quote_items_tenant_id_execution_status",
                schema: "auto",
                table: "quote_items",
                columns: new[] { "tenant_id", "execution_status" });

            migrationBuilder.CreateIndex(
                name: "IX_quote_items_tenant_id_quote_id",
                schema: "auto",
                table: "quote_items",
                columns: new[] { "tenant_id", "quote_id" });

            migrationBuilder.CreateIndex(
                name: "IX_quotes_tenant_id_service_order_id",
                schema: "auto",
                table: "quotes",
                columns: new[] { "tenant_id", "service_order_id" });

            migrationBuilder.CreateIndex(
                name: "IX_quotes_tenant_id_status_valid_until",
                schema: "auto",
                table: "quotes",
                columns: new[] { "tenant_id", "status", "valid_until" });

            migrationBuilder.CreateIndex(
                name: "ux_quotes_tenant_os_version",
                schema: "auto",
                table: "quotes",
                columns: new[] { "tenant_id", "service_order_id", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_receivables_tenant_id_customer_id",
                schema: "auto",
                table: "receivables",
                columns: new[] { "tenant_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_receivables_tenant_id_service_order_id_installment_number",
                schema: "auto",
                table: "receivables",
                columns: new[] { "tenant_id", "service_order_id", "installment_number" });

            migrationBuilder.CreateIndex(
                name: "IX_receivables_tenant_id_status_due_date",
                schema: "auto",
                table: "receivables",
                columns: new[] { "tenant_id", "status", "due_date" });

            migrationBuilder.CreateIndex(
                name: "IX_reminders_tenant_id_appointment_id",
                schema: "auto",
                table: "reminders",
                columns: new[] { "tenant_id", "appointment_id" });

            migrationBuilder.CreateIndex(
                name: "IX_reminders_tenant_id_customer_id_created_at",
                schema: "auto",
                table: "reminders",
                columns: new[] { "tenant_id", "customer_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_reminders_tenant_id_dedupe_key",
                schema: "auto",
                table: "reminders",
                columns: new[] { "tenant_id", "dedupe_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reminders_tenant_id_service_order_id",
                schema: "auto",
                table: "reminders",
                columns: new[] { "tenant_id", "service_order_id" });

            migrationBuilder.CreateIndex(
                name: "IX_reminders_tenant_id_status_due_at",
                schema: "auto",
                table: "reminders",
                columns: new[] { "tenant_id", "status", "due_at" });

            migrationBuilder.CreateIndex(
                name: "IX_reminders_tenant_id_type_status_due_at",
                schema: "auto",
                table: "reminders",
                columns: new[] { "tenant_id", "type", "status", "due_at" });

            migrationBuilder.CreateIndex(
                name: "IX_reminders_tenant_id_vehicle_id_type_created_at",
                schema: "auto",
                table: "reminders",
                columns: new[] { "tenant_id", "vehicle_id", "type", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_service_warranties_tenant_id_claimed_in_service_order_id",
                schema: "auto",
                table: "service_warranties",
                columns: new[] { "tenant_id", "claimed_in_service_order_id" });

            migrationBuilder.CreateIndex(
                name: "IX_service_warranties_tenant_id_customer_id",
                schema: "auto",
                table: "service_warranties",
                columns: new[] { "tenant_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_service_warranties_tenant_id_quote_item_id",
                schema: "auto",
                table: "service_warranties",
                columns: new[] { "tenant_id", "quote_item_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_service_warranties_tenant_id_service_order_id",
                schema: "auto",
                table: "service_warranties",
                columns: new[] { "tenant_id", "service_order_id" });

            migrationBuilder.CreateIndex(
                name: "IX_service_warranties_tenant_id_status_ends_at",
                schema: "auto",
                table: "service_warranties",
                columns: new[] { "tenant_id", "status", "ends_at" });

            migrationBuilder.CreateIndex(
                name: "IX_service_warranties_tenant_id_vehicle_id_status",
                schema: "auto",
                table: "service_warranties",
                columns: new[] { "tenant_id", "vehicle_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_work_logs_tenant_id_quote_item_id",
                schema: "auto",
                table: "work_logs",
                columns: new[] { "tenant_id", "quote_item_id" });

            migrationBuilder.CreateIndex(
                name: "IX_work_logs_tenant_id_service_order_id",
                schema: "auto",
                table: "work_logs",
                columns: new[] { "tenant_id", "service_order_id" });

            migrationBuilder.CreateIndex(
                name: "IX_work_logs_tenant_id_user_id_ended_at",
                schema: "auto",
                table: "work_logs",
                columns: new[] { "tenant_id", "user_id", "ended_at" });

            // ── Escrito à mão: índices que a configuração da entidade não pode declarar ──
            //
            // UM APONTAMENTO ABERTO POR MECÂNICO. É um índice PARCIAL, e por isso não está em
            // WorkLogConfiguration: o SQLite dos testes não tem `HasFilter`, e um único global
            // (tenant, usuário) proibiria o segundo apontamento FECHADO do mesmo dia — o mecânico
            // não poderia trabalhar em duas OS seguidas. O WorkLogService já garante a regra em
            // código (fecha o anterior com OtherJob na mesma transação); este índice é a rede para
            // o caso que o código não cobre: duas abas do mesmo mecânico tocando "Iniciar" juntas.
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX ux_work_logs_aberto_por_usuario
                ON auto.work_logs (tenant_id, user_id)
                WHERE ended_at IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "checklist_items",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "checklist_results",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "commissions",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "part_requests",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "payments",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "quote_items",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "receivables",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "reminders",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "service_warranties",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "work_logs",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "checklist_templates",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "quotes",
                schema: "auto");
        }
    }
}
