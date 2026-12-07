using MareAuto.Domain.Abstractions;

namespace MareAuto.Tests.Fundacao;

/// <summary>
/// <see cref="IFileStorage.EhChavePublica"/> decide o que `GET /api/arquivos/{key}` serve SEM
/// autenticação e SEM token assinado. É um limite de segurança: o que entra aqui fica visível para
/// quem souber a URL, para sempre. Por isso o teste é exaustivo nos dois sentidos — o que tem de
/// passar e, principalmente, o que NÃO pode.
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
    /// por dias. É o nome de quem está mandando a mensagem: já é público por definição.
    /// </summary>
    [Fact]
    public void Logo_da_oficina_e_publico()
    {
        var chave = Chave("logo");
        Assert.StartsWith($"tenants/{Tenant:N}/logo/", chave, StringComparison.Ordinal);
        Assert.True(IFileStorage.EhChavePublica(chave));
    }

    /// <summary>
    /// A lista do que fica de fora é o ponto do teste. Foto de veículo mostra o carro e a garagem do
    /// cliente; anexo de OS pode ser documento; assinatura é dado pessoal; o termo tem nome e CPF.
    /// Nenhum deles pode virar público por alguém ter alargado a regra do logo sem perceber.
    /// </summary>
    [Theory]
    [InlineData("checkin")]
    [InlineData("anexos")]
    [InlineData("assinaturas")]
    [InlineData("termos")]
    [InlineData("uploads")]
    [InlineData("avatares")]
    public void Escopo_com_dado_de_cliente_nao_e_publico(string escopo) =>
        Assert.False(IFileStorage.EhChavePublica(Chave(escopo)));

    /// <summary>
    /// Tentativas de passar por logo sem ser logo. `logotipo` compartilha o prefixo e precisa falhar:
    /// a checagem é pelo SEGMENTO inteiro, não por "começa com".
    /// </summary>
    [Theory]
    [InlineData("logotipo")]
    [InlineData("logos")]
    [InlineData("log")]
    public void Escopo_parecido_com_logo_nao_passa(string escopo) =>
        Assert.False(IFileStorage.EhChavePublica(Chave(escopo)));

    [Theory]
    [InlineData("tenants/naoehguid/logo/2026/12/a.png")]
    [InlineData("logo/2026/12/a.png")]
    [InlineData("tenants/")]
    [InlineData("")]
    public void Chave_malformada_nao_e_publica(string chave) =>
        Assert.False(IFileStorage.EhChavePublica(chave));

    /// <summary>
    /// `logo` em outra posição do caminho não vale: só o escopo logo DEPOIS do tenant é público.
    /// Sem isto, `tenants/{id}/anexos/logo/segredo.pdf` passaria.
    /// </summary>
    [Fact]
    public void Logo_no_meio_do_caminho_nao_vale() =>
        Assert.False(IFileStorage.EhChavePublica($"tenants/{Tenant:N}/anexos/logo/contrato.pdf"));
}
