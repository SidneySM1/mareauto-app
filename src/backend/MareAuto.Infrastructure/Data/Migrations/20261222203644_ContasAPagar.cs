using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MareAuto.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ContasAPagar : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // defaultValue 28 e não 0 (que é o que o EF gera sozinho): nas oficinas que JÁ existem
            // esta coluna nasce com o valor do backfill, e com 0 a conta do fornecedor venceria no
            // mesmo dia do recebimento. O padrão em C# é 28; aqui é só o mesmo número para quem já
            // tem linha na tabela.
            migrationBuilder.AddColumn<int>(
                name: "payable_default_term_days",
                schema: "auto",
                table: "tenant_settings",
                type: "integer",
                nullable: false,
                defaultValue: 28);

            migrationBuilder.AddColumn<int>(
                name: "dia_do_pagamento",
                schema: "auto",
                table: "app_users",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "salario_mensal",
                schema: "auto",
                table: "app_users",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "expense_categories",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    kind = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    is_system_default = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_expense_categories", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "payable_schedules",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    description = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: true),
                    payee_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    expense_category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    frequency = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    interval = table.Column<int>(type: "integer", nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    day_of_month = table.Column<int>(type: "integer", nullable: false),
                    use_last_day_of_month = table.Column<bool>(type: "boolean", nullable: false),
                    weekend_rule = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    end_date = table.Column<DateOnly>(type: "date", nullable: true),
                    max_occurrences = table.Column<int>(type: "integer", nullable: true),
                    generated_count = table.Column<int>(type: "integer", nullable: false),
                    next_due_date = table.Column<DateOnly>(type: "date", nullable: true),
                    lead_days = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    paused_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    pause_reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ended_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payable_schedules", x => x.id);
                    table.ForeignKey(
                        name: "FK_payable_schedules_expense_categories_expense_category_id",
                        column: x => x.expense_category_id,
                        principalSchema: "auto",
                        principalTable: "expense_categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payables",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: true),
                    payee_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    expense_category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    description = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: false),
                    issue_date = table.Column<DateOnly>(type: "date", nullable: true),
                    competence = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    paid_amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    origin = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    payable_schedule_id = table.Column<Guid>(type: "uuid", nullable: true),
                    occurrence_number = table.Column<int>(type: "integer", nullable: true),
                    occurrence_count = table.Column<int>(type: "integer", nullable: true),
                    source_key = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    source_id = table.Column<Guid>(type: "uuid", nullable: true),
                    paid_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    approved_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    reminders_sent = table.Column<int>(type: "integer", nullable: false),
                    last_reminder_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    document_file_key = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    barcode_line = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payables", x => x.id);
                    table.ForeignKey(
                        name: "FK_payables_expense_categories_expense_category_id",
                        column: x => x.expense_category_id,
                        principalSchema: "auto",
                        principalTable: "expense_categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payables_payable_schedules_payable_schedule_id",
                        column: x => x.payable_schedule_id,
                        principalSchema: "auto",
                        principalTable: "payable_schedules",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payable_payments",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    payable_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    late_fee = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    discount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    cash_out = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    paid_on = table.Column<DateOnly>(type: "date", nullable: false),
                    reference = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    paid_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    receipt_file_key = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    reversal_of_id = table.Column<Guid>(type: "uuid", nullable: true),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payable_payments", x => x.id);
                    table.ForeignKey(
                        name: "FK_payable_payments_payables_payable_id",
                        column: x => x.payable_id,
                        principalSchema: "auto",
                        principalTable: "payables",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_expense_categories_tenant_id_is_active_sort_order",
                schema: "auto",
                table: "expense_categories",
                columns: new[] { "tenant_id", "is_active", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "ux_expense_categories_tenant_code",
                schema: "auto",
                table: "expense_categories",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_payable_payments_payable_id",
                schema: "auto",
                table: "payable_payments",
                column: "payable_id");

            migrationBuilder.CreateIndex(
                name: "IX_payable_payments_tenant_id_paid_on",
                schema: "auto",
                table: "payable_payments",
                columns: new[] { "tenant_id", "paid_on" });

            migrationBuilder.CreateIndex(
                name: "IX_payable_payments_tenant_id_payable_id",
                schema: "auto",
                table: "payable_payments",
                columns: new[] { "tenant_id", "payable_id" });

            migrationBuilder.CreateIndex(
                name: "IX_payable_schedules_expense_category_id",
                schema: "auto",
                table: "payable_schedules",
                column: "expense_category_id");

            migrationBuilder.CreateIndex(
                name: "IX_payable_schedules_tenant_id_status_next_due_date",
                schema: "auto",
                table: "payable_schedules",
                columns: new[] { "tenant_id", "status", "next_due_date" });

            migrationBuilder.CreateIndex(
                name: "IX_payables_expense_category_id",
                schema: "auto",
                table: "payables",
                column: "expense_category_id");

            migrationBuilder.CreateIndex(
                name: "IX_payables_payable_schedule_id",
                schema: "auto",
                table: "payables",
                column: "payable_schedule_id");

            migrationBuilder.CreateIndex(
                name: "IX_payables_tenant_id_expense_category_id_due_date",
                schema: "auto",
                table: "payables",
                columns: new[] { "tenant_id", "expense_category_id", "due_date" });

            migrationBuilder.CreateIndex(
                name: "IX_payables_tenant_id_status_due_date",
                schema: "auto",
                table: "payables",
                columns: new[] { "tenant_id", "status", "due_date" });

            migrationBuilder.CreateIndex(
                name: "IX_payables_tenant_id_supplier_id",
                schema: "auto",
                table: "payables",
                columns: new[] { "tenant_id", "supplier_id" });

            migrationBuilder.CreateIndex(
                name: "ux_payables_tenant_number",
                schema: "auto",
                table: "payables",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_payables_tenant_schedule_occurrence",
                schema: "auto",
                table: "payables",
                columns: new[] { "tenant_id", "payable_schedule_id", "occurrence_number" },
                unique: true,
                filter: "payable_schedule_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_payables_tenant_source",
                schema: "auto",
                table: "payables",
                columns: new[] { "tenant_id", "source_key" },
                unique: true,
                filter: "source_key IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "payable_payments",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "payables",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "payable_schedules",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "expense_categories",
                schema: "auto");

            migrationBuilder.DropColumn(
                name: "payable_default_term_days",
                schema: "auto",
                table: "tenant_settings");

            migrationBuilder.DropColumn(
                name: "dia_do_pagamento",
                schema: "auto",
                table: "app_users");

            migrationBuilder.DropColumn(
                name: "salario_mensal",
                schema: "auto",
                table: "app_users");
        }
    }
}
