using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MareAuto.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class PushNoNavegador : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "push_enviado_em",
                schema: "auto",
                table: "notifications",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "push_subscriptions",
                schema: "auto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    endpoint = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    p256dh = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    auth = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    user_agent = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    ultimo_envio_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    desativada_em = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ultimo_erro = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_push_subscriptions", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_notifications_push_pendente",
                schema: "auto",
                table: "notifications",
                columns: new[] { "tenant_id", "created_at" },
                filter: "push_enviado_em IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_push_subscriptions_tenant_id_endpoint",
                schema: "auto",
                table: "push_subscriptions",
                columns: new[] { "tenant_id", "endpoint" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_push_subscriptions_tenant_id_user_id_desativada_em",
                schema: "auto",
                table: "push_subscriptions",
                columns: new[] { "tenant_id", "user_id", "desativada_em" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "push_subscriptions",
                schema: "auto");

            migrationBuilder.DropIndex(
                name: "ix_notifications_push_pendente",
                schema: "auto",
                table: "notifications");

            migrationBuilder.DropColumn(
                name: "push_enviado_em",
                schema: "auto",
                table: "notifications");
        }
    }
}
