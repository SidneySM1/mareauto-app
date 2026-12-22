using System.Security.Claims;
using MareAuto.API.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using Microsoft.AspNetCore.Http;

namespace MareAuto.Tests.Fundacao;

/// <summary>Matriz de REQUISITOS §3 em <c>Permissoes</c> (FUN-03).</summary>
public class PermissoesTests
{
    [Fact]
    public void Matriz_cobre_todas_as_linhas_de_REQUISITOS_3_sem_repetir()
    {
        // 84 = as 75 originais + 4 de `niveis` (NIVEIS.md) + 2 de `tecnico` (biblioteca técnica)
        // + 2 de `portfolio` (a vitrine pública) + 1 de contas a pagar (`financeiro.pagar`, FIN-05).
        //
        // O NÚMERO CRAVADO É O PONTO deste teste, não um detalhe a manter: chave nova obriga quem a
        // criou a passar por aqui e, de passagem, a conferir se pôs a linha na matriz. Foi o que
        // pegou as duas de portfolio em 12/12/2026.
        Assert.Equal(84, Permissoes.Chaves.Count);
        Assert.Equal(Permissoes.Chaves.Count, Permissoes.Chaves.Distinct().Count());
        Assert.All(Permissoes.Chaves, c => Assert.Matches("^[a-z]+\\.[a-z_]+$", c));
    }

    [Fact]
    public void Owner_pode_tudo_sem_restricao()
    {
        Assert.All(Permissoes.Chaves, c => Assert.Equal(Permissoes.Modo.Total, Permissoes.ModoDe(UserRole.Owner, c)));
    }

    [Fact]
    public void Manager_pode_tudo_menos_modulos()
    {
        Assert.Equal(Permissoes.Modo.Nenhum, Permissoes.ModoDe(UserRole.Manager, Permissoes.Configuracoes.Modulos));
        Assert.All(Permissoes.Chaves.Where(c => c != Permissoes.Configuracoes.Modulos),
            c => Assert.Equal(Permissoes.Modo.Total, Permissoes.ModoDe(UserRole.Manager, c)));
    }

    [Fact]
    public void Mechanic_nao_edita_equipe_nem_ve_custo_de_peca()
    {
        Assert.False(Permissoes.Pode(UserRole.Mechanic, Permissoes.Equipe.Editar));
        Assert.False(Permissoes.Pode(UserRole.Mechanic, Permissoes.Equipe.Convidar));
        Assert.False(Permissoes.Pode(UserRole.Mechanic, Permissoes.Catalogo.VerCustoPeca));
        Assert.Equal(Permissoes.Modo.Proprio, Permissoes.ModoDe(UserRole.Mechanic, Permissoes.Os.Ver));
        Assert.Equal(Permissoes.Modo.Total, Permissoes.ModoDe(UserRole.Mechanic, Permissoes.Os.Criar));
        Assert.Equal(Permissoes.Modo.Proprio, Permissoes.ModoDe(UserRole.Mechanic, Permissoes.Execucao.MarcarPronto));
    }

    [Fact]
    public void Auxiliar_nunca_envia_orcamento_nem_marca_pronto()
    {
        Assert.False(Permissoes.Pode(UserRole.MechanicAssistant, Permissoes.Orcamento.Enviar));
        Assert.False(Permissoes.Pode(UserRole.MechanicAssistant, Permissoes.Execucao.MarcarPronto));
        Assert.False(Permissoes.Pode(UserRole.MechanicAssistant, Permissoes.Os.Criar));
    }

    [Fact]
    public void Stock_so_leitura_de_OS_e_total_no_estoque()
    {
        Assert.Equal(Permissoes.Modo.Leitura, Permissoes.ModoDe(UserRole.Stock, Permissoes.Os.Ver));
        Assert.Equal(Permissoes.Modo.Leitura, Permissoes.ModoDe(UserRole.Stock, Permissoes.Clientes.Ver));
        Assert.Equal(Permissoes.Modo.Leitura, Permissoes.ModoDe(UserRole.Stock, Permissoes.Veiculos.Ver));
        Assert.Equal(Permissoes.Modo.Nenhum, Permissoes.ModoDe(UserRole.Stock, Permissoes.Os.Criar));
        Assert.Equal(Permissoes.Modo.Nenhum, Permissoes.ModoDe(UserRole.Stock, Permissoes.Financeiro.Ver));
        Assert.Equal(Permissoes.Modo.Total, Permissoes.ModoDe(UserRole.Stock, Permissoes.Estoque.Movimentar));
        Assert.Equal(Permissoes.Modo.Total, Permissoes.ModoDe(UserRole.Stock, Permissoes.Catalogo.Editar));
        Assert.Equal(Permissoes.Modo.Total, Permissoes.ModoDe(UserRole.Stock, Permissoes.Execucao.SepararPeca));
        Assert.False(Permissoes.PodeTotal(Cria("Stock"), Permissoes.Os.Ver));
        Assert.True(Permissoes.Pode(Cria("Stock"), Permissoes.Os.Ver));
    }

    [Fact]
    public void Finance_le_OS_e_recebe_mas_nao_tem_agenda()
    {
        Assert.Equal(Permissoes.Modo.Leitura, Permissoes.ModoDe(UserRole.Finance, Permissoes.Os.Ver));
        Assert.Equal(Permissoes.Modo.Total, Permissoes.ModoDe(UserRole.Finance, Permissoes.Financeiro.Receber));
        Assert.Equal(Permissoes.Modo.Total, Permissoes.ModoDe(UserRole.Finance, Permissoes.Os.Entregar));
        Assert.Equal(Permissoes.Modo.Nenhum, Permissoes.ModoDe(UserRole.Finance, Permissoes.Agenda.Ver));
    }

    [Fact]
    public void Flags_dependem_de_TenantSettings()
    {
        Assert.Equal(Permissoes.Modo.Flag, Permissoes.ModoDe(UserRole.Mechanic, Permissoes.Orcamento.Enviar));
        Assert.Equal(Permissoes.Modo.Flag, Permissoes.ModoDe(UserRole.Mechanic, Permissoes.Os.Entregar));
        Assert.Equal(Permissoes.Modo.Flag, Permissoes.ModoDe(UserRole.Mechanic, Permissoes.Clientes.TelefoneCompleto));
        Assert.Equal(Permissoes.Modo.Flag, Permissoes.ModoDe(UserRole.MechanicAssistant, Permissoes.Clientes.TelefoneCompleto));

        var padrao = new TenantSettings();   // MechanicCanSendQuote=true, MechanicCanDeliver=false, MechanicSeesCustomerPhone=true
        Assert.Equal(Permissoes.Modo.Total, Permissoes.ModoEfetivo(UserRole.Mechanic, Permissoes.Orcamento.Enviar, padrao));
        Assert.Equal(Permissoes.Modo.Nenhum, Permissoes.ModoEfetivo(UserRole.Mechanic, Permissoes.Os.Entregar, padrao));
        Assert.Equal(Permissoes.Modo.Total, Permissoes.ModoEfetivo(UserRole.MechanicAssistant, Permissoes.Clientes.TelefoneCompleto, padrao));

        var restrito = new TenantSettings { MechanicCanSendQuote = false, MechanicSeesCustomerPhone = false, MechanicCanDeliver = true };
        var efetivas = Permissoes.Efetivas(UserRole.Mechanic, restrito);
        Assert.DoesNotContain(Permissoes.Orcamento.Enviar, efetivas);
        Assert.DoesNotContain(Permissoes.Clientes.TelefoneCompleto, efetivas);
        Assert.Contains(Permissoes.Os.Entregar, efetivas);
        Assert.Contains(Permissoes.Os.Ver, efetivas);                 // p entra na lista efetiva
        Assert.DoesNotContain(Permissoes.Equipe.Ver, efetivas);

        Assert.Equal(nameof(TenantSettings.MechanicCanSendQuote), Permissoes.NomeDaFlag(Permissoes.Orcamento.Enviar));
        Assert.Null(Permissoes.NomeDaFlag(Permissoes.Os.Criar));

        // Sem settings carregadas, flag fecha (fail-safe).
        Assert.Equal(Permissoes.Modo.Nenhum, Permissoes.ModoEfetivo(UserRole.Mechanic, Permissoes.Orcamento.Enviar, null));
    }

    [Fact]
    public void Modos_efetivos_para_o_front()
    {
        var modos = Permissoes.ModosEfetivos(UserRole.Stock, new TenantSettings());
        Assert.Equal("leitura", modos[Permissoes.Os.Ver]);
        Assert.Equal("total", modos[Permissoes.Estoque.Ver]);
        Assert.False(modos.ContainsKey(Permissoes.Os.Criar));

        var mec = Permissoes.ModosEfetivos(UserRole.Mechanic, new TenantSettings());
        Assert.Equal("proprio", mec[Permissoes.Os.Ver]);
    }

    [Fact]
    public void Exigir_devolve_403_sem_permissao_e_null_quando_pode()
    {
        var stock = Cria("Stock");
        var resultado = Permissoes.Exigir(stock, Permissoes.Os.Criar);
        Assert.NotNull(resultado);
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsAssignableFrom<IStatusCodeHttpResult>(resultado).StatusCode);

        Assert.Null(Permissoes.Exigir(Cria("Owner"), Permissoes.Os.Criar));
        Assert.Null(Permissoes.Exigir(stock, Permissoes.Estoque.Ver));
        Assert.NotNull(Permissoes.ExigirTotal(Cria("Mechanic"), Permissoes.Os.Ver));
    }

    [Fact]
    public void Papel_desconhecido_ou_ausente_nao_pode_nada()
    {
        Assert.False(Permissoes.Pode(Cria("Hacker"), Permissoes.Os.Ver));
        Assert.False(Permissoes.Pode(new DefaultHttpContext(), Permissoes.Catalogo.Ver));
        Assert.Equal(Permissoes.Modo.Nenhum, Permissoes.ModoDe((string?)null, Permissoes.Catalogo.Ver));
        Assert.Equal(Permissoes.Modo.Nenhum, Permissoes.ModoDe(UserRole.Owner, "chave.inexistente"));
    }

    private static HttpContext Cria(string papel)
    {
        var ctx = new DefaultHttpContext();
        ctx.User = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("sub", Guid.NewGuid().ToString()),
            new Claim("tenant_id", Guid.NewGuid().ToString()),
            new Claim("role", papel),
        ], "Test"));
        return ctx;
    }
}
