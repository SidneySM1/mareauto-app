using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MareAuto.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class CobrancaPix : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "payment_charge_id",
                schema: "auto",
                table: "payments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "receipt_file_key",
                schema: "auto",
                table: "payments",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "payment_charges",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    receivable_id = table.Column<Guid>(type: "uuid", nullable: true),
                    provider = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    provider_charge_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    provider_status = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    tx_id = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    copy_paste = table.Column<string>(type: "text", nullable: true),
                    qr_image_base64 = table.Column<string>(type: "text", nullable: true),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    paid_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    payment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payment_charges", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_payment_charges_tenant_id_provider_charge_id",
                schema: "auto",
                table: "payment_charges",
                columns: new[] { "tenant_id", "provider_charge_id" });

            migrationBuilder.CreateIndex(
                name: "IX_payment_charges_tenant_id_service_order_id_status",
                schema: "auto",
                table: "payment_charges",
                columns: new[] { "tenant_id", "service_order_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_payment_charges_tenant_id_tx_id",
                schema: "auto",
                table: "payment_charges",
                columns: new[] { "tenant_id", "tx_id" });

            // ── Escrito à mão: o que a configuração da entidade não consegue declarar ──

            // UMA COBRANÇA VIVA POR OS (FIN-09). Índice PARCIAL, e por isso fora da Configuration:
            // `HasFilter` não existe no provedor SQLite dos testes. O serviço já reaproveita a
            // cobrança aberta antes de emitir outra, mas dois cliques simultâneos no botão passariam
            // pela checagem de código ao mesmo tempo — e duas cobranças do mesmo saldo é um cliente
            // pagando duas vezes, que é dinheiro de verdade e não um registro feio.
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX ux_payment_charges_viva_por_os
                ON auto.payment_charges (tenant_id, service_order_id)
                WHERE status = 'Pending';
                """);

            // O id do provedor é único no provedor, e o webhook procura por ele. Parcial porque a
            // coluna é nula enquanto a cobrança não foi aceita lá.
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX ux_payment_charges_provider_id
                ON auto.payment_charges (tenant_id, provider, provider_charge_id)
                WHERE provider_charge_id IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "payment_charges",
                schema: "auto");

            migrationBuilder.DropColumn(
                name: "payment_charge_id",
                schema: "auto",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "receipt_file_key",
                schema: "auto",
                table: "payments");
        }
    }
}
