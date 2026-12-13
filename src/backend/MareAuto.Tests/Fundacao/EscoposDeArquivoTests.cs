using MareAuto.Domain.Abstractions;

namespace MareAuto.Tests.Fundacao;

/// <summary>
/// O catálogo de escopos é a arquitetura de chaves do armazenamento: oficina pelo prefixo do
/// tenant, domínio pela pasta, e nada fora da lista.
///
/// <para>
/// O teste guarda duas coisas que não dão erro quando quebram. A primeira é o catálogo FECHADO: o
/// escopo chegava como texto livre no upload, e pasta inventada no bucket da plataforma não quebra
/// nada — só fica lá, sem ninguém saber de onde veio. A segunda é a COMPATIBILIDADE: já existem
/// arquivos gravados com <c>{yyyy}/{MM}</c> em escopos que hoje não particionam mais, e eles têm de
/// continuar a ser lidos e a valer como públicos.
/// </para>
/// </summary>
public class EscoposDeArquivoTests
{
    private static readonly Guid Tenant = Guid.Parse("0199a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b");
    private static string Prefixo => $"tenants/{Tenant:N}/";

    [Fact]
    public void O_catalogo_nao_tem_nome_repetido() =>
        Assert.Equal(EscoposDeArquivo.Todos.Count, EscoposDeArquivo.Todos.Select(e => e.Nome).Distinct(StringComparer.Ordinal).Count());

    /// <summary>
    /// Todo nome do catálogo gera chave válida para os dois provedores. Um nome com acento, espaço
    /// ou barra passaria pelo compilador e só estouraria no primeiro upload daquele escopo.
    /// </summary>
    [Fact]
    public void Todo_escopo_do_catalogo_gera_chave_que_o_storage_aceita()
    {
        foreach (var escopo in EscoposDeArquivo.Todos)
        {
            var chave = IFileStorage.NovaChave(Tenant, escopo.Nome, "foto.JPG");

            Assert.True(MareAuto.Infrastructure.Services.Storage.LocalFileStorage.ChaveValida(chave), chave);
            Assert.StartsWith($"{Prefixo}{escopo.Nome}/", chave, StringComparison.Ordinal);
            Assert.EndsWith(".jpg", chave, StringComparison.Ordinal);
            Assert.Equal(Tenant, IFileStorage.TenantDaChave(chave));
            Assert.Equal(escopo, IFileStorage.EscopoDaChave(chave));
        }
    }

    /// <summary>
    /// Escopo fora do catálogo é ERRO, e barulhento. Antes virava pasta nova em silêncio — o
    /// <c>escopoLimpo</c> só tirava os caracteres que o storage não aceita.
    /// </summary>
    [Theory]
    [InlineData("inventado")]
    [InlineData("checkin")]       // existia na cabeça de quem chamou, nunca no storage
    [InlineData("avatares")]      // o nome certo é `usuarios`
    [InlineData("LOGO")]          // o catálogo é sensível a caixa: a pasta gravada é minúscula
    [InlineData("../segredo")]
    [InlineData("")]
    public void Escopo_fora_do_catalogo_e_recusado(string escopo)
    {
        var erro = Assert.Throws<ArgumentException>(() => IFileStorage.NovaChave(Tenant, escopo, "a.png"));
        Assert.Contains("Escopo de armazenamento desconhecido", erro.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Quem ACUMULA parte por mês; quem é SUBSTITUÍVEL não. A pasta de anexo de OS cresce para
    /// sempre e um dia alguém precisa listar ou limpar por período; a do logo tem um arquivo por
    /// troca, e <c>2026/12/</c> ali só esconde qual é o atual.
    /// </summary>
    [Theory]
    [InlineData(EscoposDeArquivo.Os, true)]
    [InlineData(EscoposDeArquivo.OsAssinaturas, true)]
    [InlineData(EscoposDeArquivo.Orcamentos, true)]
    [InlineData(EscoposDeArquivo.Veiculos, true)]
    [InlineData(EscoposDeArquivo.Financeiro, true)]
    [InlineData(EscoposDeArquivo.Uploads, true)]
    [InlineData(EscoposDeArquivo.Logo, false)]
    [InlineData(EscoposDeArquivo.Portfolio, false)]
    [InlineData(EscoposDeArquivo.Usuarios, false)]
    public void A_particao_por_mes_segue_o_catalogo(string escopo, bool esperaMes)
    {
        var agora = DateTime.UtcNow;
        var chave = IFileStorage.NovaChave(Tenant, escopo, "a.pdf");
        var depoisDoEscopo = chave[(Prefixo.Length + escopo.Length + 1)..];

        Assert.Equal(esperaMes, EscoposDeArquivo.Obter(escopo)!.PorMes);
        if (esperaMes)
            Assert.StartsWith($"{agora:yyyy}/{agora:MM}/", depoisDoEscopo, StringComparison.Ordinal);
        else
            Assert.DoesNotContain('/', depoisDoEscopo);
    }

    /// <summary>
    /// O id informado manda no nome do arquivo: é o que liga a chave à entidade (anexo, orçamento,
    /// veículo) e o que faz o mesmo veículo não espalhar foto em pasta diferente a cada upload.
    /// </summary>
    [Fact]
    public void O_id_informado_vira_o_nome_do_arquivo()
    {
        var id = Guid.CreateVersion7();
        Assert.EndsWith($"{id:N}.pdf", IFileStorage.NovaChave(Tenant, EscoposDeArquivo.Orcamentos, "orcamento.pdf", id), StringComparison.Ordinal);
    }

    /// <summary>
    /// CHAVE ANTIGA CONTINUA LIDA. O logo gravado com <c>{yyyy}/{MM}</c> (formato de antes) tem de
    /// seguir resolvendo para o escopo `logo` e, portanto, continuar público — senão o logo
    /// desaparece de toda página pública já enviada por WhatsApp.
    /// </summary>
    [Theory]
    [InlineData("logo/2026/12/aaa.png", true)]
    [InlineData("logo/aaa.png", true)]
    [InlineData("os/2026/12/aaa.jpg", false)]
    [InlineData("usuarios/2026/12/aaa.jpg", false)]
    public void Chave_do_formato_antigo_resolve_o_mesmo_escopo(string resto, bool publico)
    {
        var chave = Prefixo + resto;

        Assert.NotNull(IFileStorage.EscopoDaChave(chave));
        Assert.Equal(publico, IFileStorage.EhChavePublica(chave));
    }

    /// <summary>
    /// Pasta que nunca passou pelo catálogo (ou que saiu dele) não tem escopo — e, por consequência,
    /// não é pública. É o que impede que alargar o catálogo abra um arquivo antigo sem querer.
    /// </summary>
    [Theory]
    [InlineData("anexos/2026/12/contrato.pdf")]
    [InlineData("termos/2026/12/termo.pdf")]
    [InlineData("logotipo/2026/12/a.png")]
    public void Pasta_fora_do_catalogo_nao_tem_escopo(string resto)
    {
        Assert.Null(IFileStorage.EscopoDaChave(Prefixo + resto));
        Assert.False(IFileStorage.EhChavePublica(Prefixo + resto));
    }

    /// <summary>
    /// Os caches globais não têm tenant nem escopo: são da plataforma e iguais para toda oficina
    /// (prévia do modelo, logo da marca). O de diagnóstico também é global, mas NÃO é público.
    /// </summary>
    [Theory]
    [InlineData("vehicle-images/honda/civic.webp", true)]
    [InlineData("brand-logos/fiat.svg", true)]
    [InlineData("diagnostico/teste-abc.txt", false)]
    public void Prefixo_global_e_publico_so_quando_declarado(string chave, bool publico)
    {
        Assert.Null(IFileStorage.TenantDaChave(chave));
        Assert.Null(IFileStorage.EscopoDaChave(chave));
        Assert.Equal(publico, IFileStorage.EhChavePublica(chave));
    }
}
