using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MareAuto.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class CobrancaMultiMeio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "checkout_url",
                schema: "auto",
                table: "payment_charges",
                type: "text",
                nullable: true);

            // defaultValue 1 e não 0: "zero parcelas" não existe, e é o valor que a linha teria se
            // alguém inserisse fora do EF (a entidade já nasce com 1).
            migrationBuilder.AddColumn<int>(
                name: "installments",
                schema: "auto",
                table: "payment_charges",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<string>(
                name: "method",
                schema: "auto",
                table: "payment_charges",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "net_amount",
                schema: "auto",
                table: "payment_charges",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "checkout_url",
                schema: "auto",
                table: "payment_charges");

            migrationBuilder.DropColumn(
                name: "installments",
                schema: "auto",
                table: "payment_charges");

            migrationBuilder.DropColumn(
                name: "method",
                schema: "auto",
                table: "payment_charges");

            migrationBuilder.DropColumn(
                name: "net_amount",
                schema: "auto",
                table: "payment_charges");
        }
    }
}
