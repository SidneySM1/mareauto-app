using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MareAuto.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Apaga as linhas de <c>storage</c> e <c>email</c> de <c>auto.integration_settings</c>.
    ///
    /// Em 13/12/2026 os dois deixaram de ser integração por oficina e passaram a ser da
    /// PLATAFORMA, lidos do ambiente (<c>Aws__*</c>). Nenhuma tela alcança mais essas linhas e
    /// nenhum código as lê — o armazenamento de verdade NUNCA veio delas, sempre veio do ambiente.
    ///
    /// Apagar e não deixar órfã porque a linha de <c>storage</c> nascia LIGADA em todo
    /// provisionamento, e o <c>secrets_encrypted</c> dela podia guardar access key e secret key de
    /// bucket. Segredo que ninguém mais vê é segredo que ninguém mais rotaciona.
    ///
    /// NÃO mexe em esquema: o snapshot do modelo é idêntico ao da migration anterior. É uma
    /// migration de dados, e é por isso que existe apesar de o <c>dotnet ef</c> ter gerado o
    /// <c>Up()</c> vazio.
    ///
    /// O sistema não depende de ela ter rodado: o catálogo de provedores manda na lista, o
    /// endpoint responde 404 para provedor fora dele e o leitor devolve `false`. Banco que não
    /// recebeu esta migration continua funcionando — só continua guardando a linha morta.
    /// </summary>
    public partial class IntegracoesDaPlataforma : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "DELETE FROM auto.integration_settings WHERE provider IN ('storage', 'email');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Vazio de propósito: o que foi apagado era configuração que nenhum código lia, e a
            // chave de criptografia pode ter mudado desde então. Recriar linha com segredo ilegível
            // seria pior que não recriar — quem precisar volta pela tela, que não existe mais.
        }
    }
}
