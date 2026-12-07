using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MareAuto.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class Onda2d : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "purchase_orders",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    expected_at = table.Column<DateOnly>(type: "date", nullable: true),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    sent_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    received_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    cancelled_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    cancel_reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    created_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_orders", x => x.id);
                    table.ForeignKey(
                        name: "FK_purchase_orders_suppliers_supplier_id",
                        column: x => x.supplier_id,
                        principalSchema: "auto",
                        principalTable: "suppliers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "radar_suggestions",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    vehicle_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    batch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    generated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    priority = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    score = table.Column<int>(type: "integer", nullable: false),
                    signals_json = table.Column<string>(type: "jsonb", nullable: false),
                    headline = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    body = table.Column<string>(type: "text", nullable: false),
                    message_preview = table.Column<string>(type: "text", nullable: false),
                    suggested_service_ids = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    estimated_km = table.Column<int>(type: "integer", nullable: true),
                    km_estimated = table.Column<bool>(type: "boolean", nullable: false),
                    sendable = table.Column<bool>(type: "boolean", nullable: false),
                    ai_model = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    ai_tokens = table.Column<int>(type: "integer", nullable: true),
                    ai_fallback = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    skipped_by_user_ids = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    shown_count = table.Column<int>(type: "integer", nullable: false),
                    first_shown_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    last_shown_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    decided_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    not_applicable_reason = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    not_applicable_note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    snoozed_until = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    outbox_message_id = table.Column<Guid>(type: "uuid", nullable: true),
                    final_message = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_radar_suggestions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "scheduled_report_runs",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    report_key = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    run_date = table.Column<DateOnly>(type: "date", nullable: false),
                    sent_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    destination = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    summary_json = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_scheduled_report_runs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "stock_movements",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    part_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    balance_after = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    reserved_after = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quote_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    purchase_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    part_request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_movements", x => x.id);
                    table.ForeignKey(
                        name: "FK_stock_movements_parts_part_id",
                        column: x => x.part_id,
                        principalSchema: "auto",
                        principalTable: "parts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_order_items",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    part_id = table.Column<Guid>(type: "uuid", nullable: true),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    received_quantity = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    part_request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_order_items", x => x.id);
                    table.ForeignKey(
                        name: "FK_purchase_order_items_parts_part_id",
                        column: x => x.part_id,
                        principalSchema: "auto",
                        principalTable: "parts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_order_items_purchase_orders_purchase_order_id",
                        column: x => x.purchase_order_id,
                        principalSchema: "auto",
                        principalTable: "purchase_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_order_items_part_id",
                schema: "auto",
                table: "purchase_order_items",
                column: "part_id");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_order_items_purchase_order_id",
                schema: "auto",
                table: "purchase_order_items",
                column: "purchase_order_id");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_order_items_tenant_id_part_id",
                schema: "auto",
                table: "purchase_order_items",
                columns: new[] { "tenant_id", "part_id" });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_order_items_tenant_id_part_request_id",
                schema: "auto",
                table: "purchase_order_items",
                columns: new[] { "tenant_id", "part_request_id" });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_order_items_tenant_id_purchase_order_id_sort_order",
                schema: "auto",
                table: "purchase_order_items",
                columns: new[] { "tenant_id", "purchase_order_id", "sort_order" });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_orders_supplier_id",
                schema: "auto",
                table: "purchase_orders",
                column: "supplier_id");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_orders_tenant_id_number",
                schema: "auto",
                table: "purchase_orders",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_orders_tenant_id_service_order_id",
                schema: "auto",
                table: "purchase_orders",
                columns: new[] { "tenant_id", "service_order_id" });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_orders_tenant_id_status_created_at",
                schema: "auto",
                table: "purchase_orders",
                columns: new[] { "tenant_id", "status", "created_at" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "IX_radar_suggestions_tenant_id_batch_id",
                schema: "auto",
                table: "radar_suggestions",
                columns: new[] { "tenant_id", "batch_id" });

            migrationBuilder.CreateIndex(
                name: "IX_radar_suggestions_tenant_id_customer_id_status_decided_at",
                schema: "auto",
                table: "radar_suggestions",
                columns: new[] { "tenant_id", "customer_id", "status", "decided_at" });

            migrationBuilder.CreateIndex(
                name: "IX_radar_suggestions_tenant_id_service_order_id",
                schema: "auto",
                table: "radar_suggestions",
                columns: new[] { "tenant_id", "service_order_id" });

            migrationBuilder.CreateIndex(
                name: "IX_radar_suggestions_tenant_id_status_expires_at",
                schema: "auto",
                table: "radar_suggestions",
                columns: new[] { "tenant_id", "status", "expires_at" });

            migrationBuilder.CreateIndex(
                name: "IX_radar_suggestions_tenant_id_status_priority_score",
                schema: "auto",
                table: "radar_suggestions",
                columns: new[] { "tenant_id", "status", "priority", "score" });

            migrationBuilder.CreateIndex(
                name: "IX_radar_suggestions_tenant_id_vehicle_id_generated_at",
                schema: "auto",
                table: "radar_suggestions",
                columns: new[] { "tenant_id", "vehicle_id", "generated_at" });

            migrationBuilder.CreateIndex(
                name: "IX_scheduled_report_runs_tenant_id_report_key_run_date",
                schema: "auto",
                table: "scheduled_report_runs",
                columns: new[] { "tenant_id", "report_key", "run_date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_scheduled_report_runs_tenant_id_sent_at",
                schema: "auto",
                table: "scheduled_report_runs",
                columns: new[] { "tenant_id", "sent_at" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_part_id",
                schema: "auto",
                table: "stock_movements",
                column: "part_id");

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_tenant_id_part_id_created_at",
                schema: "auto",
                table: "stock_movements",
                columns: new[] { "tenant_id", "part_id", "created_at" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_tenant_id_part_request_id",
                schema: "auto",
                table: "stock_movements",
                columns: new[] { "tenant_id", "part_request_id" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_tenant_id_purchase_order_id",
                schema: "auto",
                table: "stock_movements",
                columns: new[] { "tenant_id", "purchase_order_id" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_tenant_id_service_order_id",
                schema: "auto",
                table: "stock_movements",
                columns: new[] { "tenant_id", "service_order_id" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_tenant_id_type_created_at",
                schema: "auto",
                table: "stock_movements",
                columns: new[] { "tenant_id", "type", "created_at" },
                descending: new[] { false, false, true });

            // ── Escrito à mão: o que a configuração da entidade não consegue declarar ──

            // UMA SUGESTÃO VIVA POR VEÍCULO (DOMINIO §2.13). Índice PARCIAL, e por isso fora da
            // Configuration: `HasFilter` não existe no SQLite dos testes. Sem ele, a garantia é só
            // de código (a exclusão da geração mais a revalidação no Match), e duas gerações
            // concorrentes poriam o mesmo carro duas vezes na fila — o cliente receberia duas
            // mensagens sobre o mesmo carro, que é o pior defeito possível no Radar.
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX ux_radar_viva_por_veiculo
                ON auto.radar_suggestions (tenant_id, vehicle_id)
                WHERE status IN ('Queued', 'Snoozed');
                """);

            // BUSCA GLOBAL: `LIKE '%termo%'` NÃO usa índice B-tree, e é B-tree o que as
            // Configurations declaram em `search_text`. API §22 pede resposta abaixo de 300 ms, e
            // sem isto a busca varre a tabela inteira a cada tecla digitada no Ctrl+K. As extensões
            // `pg_trgm` e `unaccent` a fundação já declara.
            //
            // GIN e não GiST: a busca é de leitura intensa e escrita rara (o `search_text` só muda
            // quando o cadastro muda), que é exatamente onde o GIN ganha.
            migrationBuilder.Sql("""
                CREATE INDEX IF NOT EXISTS ix_customers_search_trgm
                ON auto.customers USING gin (search_text gin_trgm_ops);

                CREATE INDEX IF NOT EXISTS ix_vehicles_search_trgm
                ON auto.vehicles USING gin (search_text gin_trgm_ops);

                CREATE INDEX IF NOT EXISTS ix_service_orders_search_trgm
                ON auto.service_orders USING gin (search_text gin_trgm_ops);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "purchase_order_items",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "radar_suggestions",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "scheduled_report_runs",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "stock_movements",
                schema: "auto");

            migrationBuilder.DropTable(
                name: "purchase_orders",
                schema: "auto");
        }
    }
}
