using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.ServiceOrders;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Os;

/// <summary>
/// Token do link público da OS (FUN-11; API §7.1). O que precisa valer, sempre:
/// o token é opaco e assinado, serve SÓ para o escopo <c>os</c>, morre quando a
/// <c>PublicTokenVersion</c> é incrementada ("rotacionar o link") e não vaza nada quando é inválido.
/// </summary>
public class OsPublicLinkTests : IDisposable
{
    private readonly OsBanco _banco = new();

    public void Dispose() => _banco.Dispose();

    [Fact]
    public async Task Token_valido_resolve_a_os_e_o_link_aponta_para_a_pagina_do_cliente()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = (await s.Os.CriarPelaNovaEntradaAsync(Entrada(), default)).Os!;

        var link = s.Links.Acompanhamento(os);
        Assert.StartsWith("https://app.mareauto.local/p/os/", link);

        var token = s.Links.Token(os);
        var resolvida = await s.Links.ResolverAsync(token, default);
        Assert.NotNull(resolvida);
        Assert.Equal(os.Id, resolvida!.Id);
    }

    [Fact]
    public async Task Token_de_outro_escopo_não_abre_a_os()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = (await s.Os.CriarPelaNovaEntradaAsync(Entrada(), default)).Os!;

        // Mesmo id e versão, escopo errado (optout em vez de os).
        var tokenErrado = s.Tokens.Create(PublicLinkScopes.OptOut, os.Id, os.PublicTokenVersion);
        Assert.Null(await s.Links.ResolverAsync(tokenErrado, default));
    }

    [Fact]
    public async Task Rotacionar_a_versao_derruba_o_link_antigo()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = (await s.Os.CriarPelaNovaEntradaAsync(Entrada(), default)).Os!;

        var tokenAntigo = s.Links.Token(os);
        Assert.NotNull(await s.Links.ResolverAsync(tokenAntigo, default));

        var entidade = await db.ServiceOrders.FirstAsync(o => o.Id == os.Id);
        entidade.PublicTokenVersion += 1;
        await db.SaveChangesAsync();

        Assert.Null(await s.Links.ResolverAsync(tokenAntigo, default));

        var tokenNovo = s.Links.Token(entidade);
        Assert.NotNull(await s.Links.ResolverAsync(tokenNovo, default));
        Assert.NotEqual(tokenAntigo, tokenNovo);
    }

    [Theory]
    [InlineData("")]
    [InlineData("nao-e-token")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("../../etc/passwd")]
    public async Task Token_invalido_devolve_nada_sem_erro(string token)
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        Assert.Null(await s.Links.ResolverAsync(token, default));
    }

    [Fact]
    public async Task Token_de_os_inexistente_não_resolve()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);

        var token = s.Tokens.Create(PublicLinkScopes.ServiceOrder, Guid.CreateVersion7(), 1);
        Assert.Null(await s.Links.ResolverAsync(token, default));
    }

    [Fact]
    public async Task Link_publico_resolve_sem_tenant_nos_claims()
    {
        // A rota pública é anônima: o filtro global está desligado e o recorte vem do token.
        using var dbComTenant = _banco.Novo();
        var comTenant = _banco.Montar(dbComTenant);
        var os = (await comTenant.Os.CriarPelaNovaEntradaAsync(Entrada(), default)).Os!;
        var token = comTenant.Links.Token(os);

        using var dbAnonimo = _banco.NovoSemTenant();
        var anonimo = _banco.Montar(dbAnonimo);
        var resolvida = await anonimo.Links.ResolverAsync(token, default);

        Assert.NotNull(resolvida);
        Assert.Equal(_banco.TenantId, resolvida!.TenantId);
    }

    [Fact]
    public async Task Link_de_entrega_e_de_orcamento_saem_do_mesmo_token()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = (await s.Os.CriarPelaNovaEntradaAsync(Entrada(), default)).Os!;

        var acompanhamento = s.Links.Acompanhamento(os);
        Assert.Equal(acompanhamento + "/entrega", s.Links.AssinaturaDeEntrega(os));
        Assert.Equal(acompanhamento + "/orcamento", s.Links.AprovacaoDeOrcamento(os));
    }

    private NovaEntrada Entrada() => new(
        TenantId: _banco.TenantId,
        CustomerId: _banco.ClienteId,
        VehicleId: _banco.VeiculoId,
        Queixa: "Barulho na frente ao frear",
        Km: 146_950,
        AtorId: _banco.RecepcaoId,
        AtorNome: "Recepção Teste",
        AtorPapel: UserRole.Receptionist);
}
