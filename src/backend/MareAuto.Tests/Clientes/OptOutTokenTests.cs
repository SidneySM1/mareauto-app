using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Security;

namespace MareAuto.Tests.Clientes;

/// <summary>
/// Token do opt-out público (API §4.1; FUN-11): válido, inválido e revogado por versão. É o que
/// garante que o link de "não quero receber mensagens" não vira chave para a ficha de ninguém.
/// </summary>
public sealed class OptOutTokenTests
{
    private const string Segredo = "segredo-de-teste-com-mais-de-32-caracteres";

    private static readonly IPublicLinkTokens Tokens = new PublicLinkTokens(Segredo);

    [Fact]
    public void Token_valido_abre_no_escopo_e_na_versao_do_cliente()
    {
        var clienteId = Guid.CreateVersion7();
        var token = Tokens.Create(PublicLinkScopes.OptOut, clienteId, version: 1);

        Assert.True(Tokens.TryReadId(token, out var lido));
        Assert.Equal(clienteId, lido);
        Assert.True(Tokens.Validate(token, PublicLinkScopes.OptOut, currentVersion: 1));
    }

    [Fact]
    public void Token_de_outro_escopo_nao_serve_para_opt_out()
    {
        var clienteId = Guid.CreateVersion7();
        var tokenDeOs = Tokens.Create(PublicLinkScopes.ServiceOrder, clienteId, version: 1);

        // O id até é lido (é a primeira metade do token), mas a assinatura é de outro escopo.
        Assert.True(Tokens.TryReadId(tokenDeOs, out var lido));
        Assert.Equal(clienteId, lido);
        Assert.False(Tokens.Validate(tokenDeOs, PublicLinkScopes.OptOut, currentVersion: 1));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("nao-e-token")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void Token_invalido_nao_valida(string? token)
    {
        Assert.False(Tokens.Validate(token, PublicLinkScopes.OptOut, currentVersion: 1));
    }

    [Fact]
    public void Token_assinado_com_outra_chave_nao_valida()
    {
        var clienteId = Guid.CreateVersion7();
        var outro = new PublicLinkTokens("outro-segredo-tambem-com-mais-de-32-chars");
        var token = outro.Create(PublicLinkScopes.OptOut, clienteId, version: 1);

        Assert.False(Tokens.Validate(token, PublicLinkScopes.OptOut, currentVersion: 1));
    }

    [Fact]
    public void Incrementar_a_versao_revoga_os_links_antigos()
    {
        var clienteId = Guid.CreateVersion7();
        var tokenAntigo = Tokens.Create(PublicLinkScopes.OptOut, clienteId, version: 1);

        // É o que a anonimização (PublicTokenVersion++) faz: o link já enviado deixa de abrir.
        Assert.False(Tokens.Validate(tokenAntigo, PublicLinkScopes.OptOut, currentVersion: 2));

        var tokenNovo = Tokens.Create(PublicLinkScopes.OptOut, clienteId, version: 2);
        Assert.True(Tokens.Validate(tokenNovo, PublicLinkScopes.OptOut, currentVersion: 2));
        Assert.NotEqual(tokenAntigo, tokenNovo);
    }

    [Fact]
    public void Token_de_outro_cliente_nao_abre_a_ficha_do_primeiro()
    {
        var a = Guid.CreateVersion7();
        var b = Guid.CreateVersion7();
        var tokenB = Tokens.Create(PublicLinkScopes.OptOut, b, version: 1);

        Assert.True(Tokens.TryReadId(tokenB, out var lido));
        Assert.NotEqual(a, lido);
        Assert.Equal(b, lido);
    }
}
