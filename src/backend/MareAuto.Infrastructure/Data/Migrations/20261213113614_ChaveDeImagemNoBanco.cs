using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MareAuto.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Troca a URL pela CHAVE em <c>tenants.logo_url</c>, <c>app_users.avatar_url</c> e
    /// <c>vehicles.preview_image_url</c>.
    ///
    /// As três colunas guardavam o que <c>IFileStorage.GetUrl</c> devolveu no momento do upload. No
    /// disco local o logo sobrevivia por acidente — a URL é <c>/api/arquivos/{chave}?t=…</c>, e o
    /// caminho continua valendo sem o token porque <c>logo</c> é escopo público. No S3 a mesma
    /// chamada devolve URL PRÉ-ASSINADA de uma hora, sem caminho estável por baixo: uma hora depois
    /// de salvar, o logo desaparece de toda página pública e o avatar da lista da equipe também.
    ///
    /// Depois deste conserto o código grava e espera a chave, e monta a URL na leitura
    /// (<c>EnderecoDeArquivo</c>). Esta migration deixa as linhas que já existem nesse formato.
    ///
    /// <para>
    /// <b>Como a chave é extraída.</b> Pelo FORMATO dela — <c>tenants/{32 hex}/{escopo}/…</c> —, e
    /// não por recortar um prefixo conhecido. Assim o mesmo UPDATE serve aos três formatos que
    /// podem estar gravados: caminho relativo (<c>/api/arquivos/tenants/…</c>), URL absoluta do app
    /// (<c>Storage:PublicBaseUrl</c> está preenchido em staging) e URL pré-assinada de bucket. E o
    /// <c>WHERE</c> exige algo ANTES da chave, o que torna a migration idempotente (linha já
    /// convertida não casa) e deixa intacta a URL de fora — a oficina que hospeda o logo em outro
    /// lugar — e a rota de prévia de modelo (<c>/api/vehicles/preview/imagem?brand=…</c>), que não
    /// tem <c>tenants/</c> nenhum.
    /// </para>
    ///
    /// <para>
    /// NÃO mexe em esquema: o snapshot do modelo é idêntico ao da migration anterior. É migration de
    /// DADOS, e é por isso que existe apesar de o <c>dotnet ef</c> ter gerado o <c>Up()</c> vazio.
    /// </para>
    ///
    /// <para>
    /// O sistema não depende de ela ter rodado: <c>EnderecoDeArquivo.Chave</c> reconhece os mesmos
    /// três formatos na LEITURA e reemite a URL. Banco que não recebeu esta migration continua
    /// mostrando as imagens; só continua guardando o endereço antigo até a próxima gravação.
    /// </para>
    /// </summary>
    public partial class ChaveDeImagemNoBanco : Migration
    {
        /// <summary>Chave de arquivo de oficina, como ela aparece dentro de qualquer URL nossa.</summary>
        private const string Chave = "tenants/[0-9a-f]{32}/[A-Za-z0-9._-]+/[A-Za-z0-9._/-]+$";

        // `$$` e `{{…}}`: o padrão tem `{32}`, e com um `$` só isso seria lido como interpolação.
        private static string Converter(string tabela, string coluna) =>
            $$"""
              UPDATE auto.{{tabela}}
                 SET {{coluna}} = substring(split_part({{coluna}}, '?', 1) from '{{Chave}}')
               WHERE {{coluna}} IS NOT NULL
                 AND split_part({{coluna}}, '?', 1) ~ '.+/{{Chave}}';
              """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(Converter("tenants", "logo_url"));
            migrationBuilder.Sql(Converter("app_users", "avatar_url"));

            // A prévia do veículo guarda OU a rota <c>/api/vehicles/preview/imagem?…</c> (estável,
            // anônima, intocada pelo WHERE) OU o arquivo que a oficina enviou à mão. Só o segundo
            // caso vira chave.
            migrationBuilder.Sql(Converter("vehicles", "preview_image_url"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Vazio de propósito: não há como desfazer. A URL antiga era assinada com validade de
            // uma hora e já venceu — recriá-la daria uma coluna com endereço morto, que é
            // exatamente o defeito que esta migration tirou do banco. Quem voltar o código para a
            // versão anterior reenvia a imagem pela tela.
        }
    }
}
