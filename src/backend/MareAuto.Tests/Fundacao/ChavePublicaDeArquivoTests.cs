using MareAuto.Domain.Abstractions;

namespace MareAuto.Tests.Fundacao;

/// <summary>
/// <see cref="IFileStorage.EhChavePublica"/> decide o que `GET /api/arquivos/{key}` serve SEM
/// autenticação e SEM token assinado. É um limite de segurança: o que entra aqui fica visível para
/// quem souber a URL, para sempre. Por isso o teste é exaustivo nos dois sentidos — o que tem de
/// passar e, principalmente, o que NÃO pode.
///
/// <para>
/// Quem é público passou a ser DECLARAÇÃO do catálogo (<see cref="EscopoDeArquivo.Publico"/>), e não
/// uma regra escondida nesta função. O teste cobre a lista inteira, varrendo
/// <see cref="EscoposDeArquivo.Todos"/>: escopo novo entra no catálogo já conferido aqui, em vez de
/// aparecer meses depois como pasta pública que ninguém pretendeu abrir.
/// </para>
/// </summary>
public class ChavePublicaDeArquivoTests
{
    private static readonly Guid Tenant = Guid.Parse("0199a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b");
    private static string Chave(string escopo, string nome = "arquivo.png") =>
        IFileStorage.NovaChave(Tenant, escopo, nome);

    [Theory]
    [InlineData("vehicle-images/honda/civic/2013.webp")]
    [InlineData("brand-logos/fiat.svg")]
    public void Cache_global_de_imagem_e_publico(string chave) =>
        Assert.True(IFileStorage.EhChavePublica(chave));

    /// <summary>
    /// O logo entrou porque toda página pública mostra a marca da oficina, e `&lt;img src&gt;` não manda
    /// cabeçalho de autorização nem sobrevive à URL assinada de 1 h, enquanto o link do cliente vale
    /// por dias. É o nome de quem está mandando a mensagem: já é público por definição. A capa da
    /// vitrine entrou pelo mesmo motivo — é a fachada que a oficina escolheu mostrar.
    /// </summary>
    [Theory]
    [InlineData(EscoposDeArquivo.Logo)]
    [InlineData(EscoposDeArquivo.Portfolio)]
    public void O_que_a_oficina_mostra_de_si_e_publico(string escopo)
    {
        var chave = Chave(escopo);
        Assert.StartsWith($"tenants/{Tenant:N}/{escopo}/", chave, StringComparison.Ordinal);
        Assert.True(IFileStorage.EhChavePublica(chave));
    }

    /// <summary>
    /// A lista do que fica de fora é o ponto do teste. Foto de veículo mostra o carro e a garagem do
    /// cliente; anexo de OS pode ser documento; assinatura é dado pessoal; o comprovante tem valor
    /// pago; a foto de perfil é da pessoa que trabalha lá. Nenhum deles pode virar público por
    /// alguém ter alargado a regra do logo sem perceber.
    /// </summary>
    [Theory]
    [InlineData(EscoposDeArquivo.Os)]
    [InlineData(EscoposDeArquivo.OsAssinaturas)]
    [InlineData(EscoposDeArquivo.Orcamentos)]
    [InlineData(EscoposDeArquivo.Veiculos)]
    [InlineData(EscoposDeArquivo.Financeiro)]
    [InlineData(EscoposDeArquivo.Usuarios)]
    [InlineData(EscoposDeArquivo.Uploads)]
    public void Escopo_com_dado_de_cliente_nao_e_publico(string escopo) =>
        Assert.False(IFileStorage.EhChavePublica(Chave(escopo)));

    /// <summary>
    /// A LISTA FECHADA de escopos públicos. Serve de trava: incluir um escopo público novo quebra
    /// aqui, e quem o incluiu tem de dizer, no commit, por que aquele arquivo pode ficar aberto.
    /// </summary>
    [Fact]
    public void Somente_logo_e_vitrine_sao_publicos() =>
        Assert.Equal(
            new[] { EscoposDeArquivo.Logo, EscoposDeArquivo.Portfolio },
            EscoposDeArquivo.Todos.Where(e => e.Publico).Select(e => e.Nome).Order(StringComparer.Ordinal).ToArray());

    /// <summary>
    /// Tentativas de passar por logo sem ser logo. `logotipo` compartilha o prefixo e precisa falhar:
    /// a checagem é pelo SEGMENTO inteiro, não por "começa com". Como o escopo também não está no
    /// catálogo, a chave nem chega a ser gerada.
    /// </summary>
    [Theory]
    [InlineData("logotipo")]
    [InlineData("logos")]
    [InlineData("log")]
    public void Escopo_parecido_com_logo_nao_passa(string escopo)
    {
        Assert.False(IFileStorage.EhChavePublica($"tenants/{Tenant:N}/{escopo}/2026/12/a.png"));
        Assert.Throws<ArgumentException>(() => Chave(escopo));
    }

    [Theory]
    [InlineData("tenants/naoehguid/logo/2026/12/a.png")]
    [InlineData("logo/2026/12/a.png")]
    [InlineData("tenants/")]
    [InlineData("")]
    public void Chave_malformada_nao_e_publica(string chave) =>
        Assert.False(IFileStorage.EhChavePublica(chave));

    /// <summary>
    /// `logo` em outra posição do caminho não vale: só o escopo logo DEPOIS do tenant é público.
    /// Sem isto, `tenants/{id}/os/logo/segredo.pdf` passaria.
    /// </summary>
    [Fact]
    public void Logo_no_meio_do_caminho_nao_vale() =>
        Assert.False(IFileStorage.EhChavePublica($"tenants/{Tenant:N}/os/logo/contrato.pdf"));
}
