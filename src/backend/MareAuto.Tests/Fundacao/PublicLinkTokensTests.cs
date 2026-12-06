using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Security;

namespace MareAuto.Tests.Fundacao;

public class PublicLinkTokensTests
{
    private const string Segredo = "segredo-de-teste-com-mais-de-32-caracteres-ok";

    [Fact]
    public void Cria_e_valida_para_o_mesmo_escopo_e_versao()
    {
        var tokens = new PublicLinkTokens(Segredo);
        var id = Guid.CreateVersion7();

        var token = tokens.Create(PublicLinkScopes.ServiceOrder, id, version: 1);

        Assert.True(tokens.TryReadId(token, out var lido));
        Assert.Equal(id, lido);
        Assert.True(tokens.Validate(token, PublicLinkScopes.ServiceOrder, currentVersion: 1));
        Assert.DoesNotContain('=', token);
        Assert.DoesNotContain('+', token);
        Assert.DoesNotContain('/', token);
    }

    [Fact]
    public void Rotacionar_a_versao_invalida_o_link_antigo()
    {
        var tokens = new PublicLinkTokens(Segredo);
        var id = Guid.NewGuid();
        var antigo = tokens.Create(PublicLinkScopes.Survey, id, 1);

        Assert.False(tokens.Validate(antigo, PublicLinkScopes.Survey, currentVersion: 2));
        Assert.True(tokens.Validate(tokens.Create(PublicLinkScopes.Survey, id, 2), PublicLinkScopes.Survey, 2));
    }

    [Fact]
    public void Escopo_diferente_nao_valida()
    {
        var tokens = new PublicLinkTokens(Segredo);
        var token = tokens.Create(PublicLinkScopes.ServiceOrder, Guid.NewGuid(), 1);
        Assert.False(tokens.Validate(token, PublicLinkScopes.OptOut, 1));
    }

    [Fact]
    public void Chave_diferente_nao_valida()
    {
        var a = new PublicLinkTokens(Segredo);
        var b = new PublicLinkTokens("outro-segredo-de-teste-com-mais-de-32-caracteres");
        var token = a.Create(PublicLinkScopes.OptOut, Guid.NewGuid(), 1);
        Assert.False(b.Validate(token, PublicLinkScopes.OptOut, 1));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("!!!não-é-base64url!!!")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void Lixo_nao_valida_nem_le_id(string? token)
    {
        var tokens = new PublicLinkTokens(Segredo);
        Assert.False(tokens.TryReadId(token, out _));
        Assert.False(tokens.Validate(token, PublicLinkScopes.ServiceOrder, 1));
    }

    [Fact]
    public void Token_adulterado_nao_valida()
    {
        var tokens = new PublicLinkTokens(Segredo);
        var token = tokens.Create(PublicLinkScopes.ServiceOrder, Guid.NewGuid(), 1);

        // TROCA UM CARACTERE DO MEIO, e não o último: no Base64Url o último caractere carrega bits
        // de preenchimento que nem sempre pertencem a um byte do conteúdo, então trocá-lo às vezes
        // decodifica para exatamente os mesmos bytes e o token continua válido. O teste passava
        // quase sempre e falhava sozinho de vez em quando, dependendo do Guid sorteado.
        var meio = token.Length / 2;
        var trocado = token[meio] == 'A' ? 'B' : 'A';
        var adulterado = token[..meio] + trocado + token[(meio + 1)..];

        Assert.NotEqual(token, adulterado);
        Assert.False(tokens.Validate(adulterado, PublicLinkScopes.ServiceOrder, 1));
    }

    [Fact]
    public void Segredo_curto_falha_no_arranque() =>
        Assert.Throws<InvalidOperationException>(() => new PublicLinkTokens("curto"));
}
