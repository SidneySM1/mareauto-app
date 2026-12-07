using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Finance;
using MareAuto.Infrastructure.Services.Finance.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Financeiro;

/// <summary>
/// Comissão por item de mão de obra (FIN-04; RN-20/RN-24). O que está travado aqui: a exclusão do
/// <c>ThirdParty</c>, a precedência catálogo → usuário no percentual, a idempotência por item, o
/// período pelo mês da ENTREGA, o fechamento que só avança e as duas flags (<c>CommissionEnabled</c>
/// exige <c>FinanceEnabled</c>).
/// </summary>
public class CommissionServiceTests
{
    private static readonly DateTime Entrega = new(2026, 12, 3, 14, 0, 0, DateTimeKind.Utc);

    // ═════════════════════════ Geração ═════════════════════════

    [Fact]
    public async Task Gera_uma_linha_por_item_com_o_percentual_do_mecanico()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = banco.OsEntregue(db, 2101, 800m, Entrega);
        await db.SaveChangesAsync();

        s.Porta.Itens[os.Id] =
        [
            FinanceiroBanco.Item("Troca das pastilhas de freio", 300m),
            FinanceiroBanco.Item("Troca de óleo e filtro", 200m),
        ];

        var geradas = await s.Comissoes.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Sistema", default);
        await s.Uow.CommitAsync(default);

        Assert.Equal(2, geradas.Count);
        Assert.All(geradas, c => Assert.Equal(banco.MecanicoId, c.UserId));
        Assert.All(geradas, c => Assert.Equal(10m, c.Percent));
        Assert.All(geradas, c => Assert.Equal("2026-12", c.Period));
        Assert.All(geradas, c => Assert.Equal(CommissionStatus.Pending, c.Status));

        var pastilhas = await db.Commissions.FirstAsync(c => c.Description.StartsWith("Troca das pastilhas"));
        Assert.Equal(300m, pastilhas.BaseAmount);
        Assert.Equal(30m, pastilhas.Amount);
        Assert.Equal(Entrega, pastilhas.DeliveredAt);
    }

    [Fact]
    public async Task Percentual_do_catalogo_sobrepoe_o_do_mecanico()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = banco.OsEntregue(db, 2102, 500m, Entrega);
        var servicoEspecial = banco.ServicoDeCatalogo(db, "Retífica de cabeçote", 25m);
        var servicoComum = banco.ServicoDeCatalogo(db, "Alinhamento", null);
        await db.SaveChangesAsync();

        s.Porta.Itens[os.Id] =
        [
            FinanceiroBanco.Item("Retífica de cabeçote", 400m, catalogoId: servicoEspecial),
            FinanceiroBanco.Item("Alinhamento", 100m, catalogoId: servicoComum),
        ];

        var geradas = await s.Comissoes.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Sistema", default);
        await s.Uow.CommitAsync(default);

        var retifica = geradas.First(c => c.Description.StartsWith("Retífica"));
        Assert.Equal(25m, retifica.Percent);
        Assert.Equal(100m, retifica.Amount);

        // Serviço sem % próprio cai no padrão do mecânico (10 %).
        var alinhamento = geradas.First(c => c.Description == "Alinhamento");
        Assert.Equal(10m, alinhamento.Percent);
        Assert.Equal(10m, alinhamento.Amount);
    }

    [Fact]
    public async Task Terceiro_peca_e_taxa_ficam_de_fora()
    {
        // A porta REAL filtra por `type = 'Labor'` no SQL (FinanceQuotePort), e o FAKE abaixo NÃO
        // filtra NADA — de propósito. É assim que este teste prova a regra onde ela importa: dentro
        // do `CommissionService`. `IFinanceQuotePort` é trocável (o FinanceiroModule diz isso), e uma
        // porta que devolva a quote inteira não pode mandar peça e serviço de terceiro para a folha
        // de pagamento. FIN-04 (só mão de obra) e RN-20 (terceiro não executou) valem no serviço.
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = banco.OsEntregue(db, 2103, 1000m, Entrega);
        await db.SaveChangesAsync();

        s.Porta.Itens[os.Id] =
        [
            FinanceiroBanco.Item("Mão de obra do dia", 200m),
            new ItemComissionavel(Guid.CreateVersion7(), "Retífica em terceiro", "ThirdParty", 600m, null, null),
            new ItemComissionavel(Guid.CreateVersion7(), "Pastilha de freio (peça)", "Part", 150m, null, null),
            new ItemComissionavel(Guid.CreateVersion7(), "Taxa de pátio", "Fee", 50m, null, null),
        ];

        var geradas = await s.Comissoes.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Sistema", default);

        Assert.Single(geradas);
        Assert.Equal("Mão de obra do dia", geradas[0].Description);
        // 10 % sobre 200, e não sobre os 1.000 da OS: a base é o item, nunca o total.
        Assert.Equal(200m, geradas[0].BaseAmount);
        Assert.Equal(20m, geradas[0].Amount);
    }

    [Theory]
    [InlineData("Labor", true)]
    [InlineData("labor", true)]
    [InlineData("ThirdParty", false)]
    [InlineData("Part", false)]
    [InlineData("Fee", false)]
    [InlineData("Discount", false)]
    public void Reconhece_o_tipo_que_gera_comissao(string tipo, bool esperado)
    {
        // A regra pura, sem banco: `Tipo` chega como TEXTO da porta (é o `quote_items.type` cru de
        // outro módulo), então a comparação ignora caixa — um "labor" minúsculo de uma implementação
        // futura não pode virar comissão perdida em silêncio.
        var item = new ItemComissionavel(Guid.CreateVersion7(), "Serviço", tipo, 100m, null, null);
        Assert.Equal(esperado, CommissionService.EhComissionavel(item));
    }

    [Fact]
    public async Task Item_com_valor_zero_nao_gera_comissao()
    {
        // Item coberto por garantia nasce com preço 0 (RN-28): retrabalho não paga comissão nova.
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = banco.OsEntregue(db, 2104, 0m, Entrega);
        await db.SaveChangesAsync();

        s.Porta.Itens[os.Id] = [FinanceiroBanco.Item("Refazer o serviço em garantia", 0m)];

        var geradas = await s.Comissoes.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Sistema", default);
        Assert.Empty(geradas);
    }

    [Fact]
    public async Task Executor_do_item_vence_o_mecanico_da_os()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var auxiliar = new AppUser
        {
            TenantId = banco.TenantId,
            Name = "Auxiliar Teste",
            Email = "auxiliar@mare.local",
            Role = UserRole.MechanicAssistant,
            IsActive = true,
            PasswordHash = "hash",
            DefaultCommissionPercent = 5m,
        };
        db.AppUsers.Add(auxiliar);

        var os = banco.OsEntregue(db, 2105, 400m, Entrega);
        await db.SaveChangesAsync();

        s.Porta.Itens[os.Id] =
        [
            FinanceiroBanco.Item("Lavagem técnica", 100m, executorId: auxiliar.Id),
            FinanceiroBanco.Item("Troca da correia", 300m),
        ];

        var geradas = await s.Comissoes.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Sistema", default);

        var doAuxiliar = geradas.First(c => c.UserId == auxiliar.Id);
        Assert.Equal(5m, doAuxiliar.Percent);
        Assert.Equal(5m, doAuxiliar.Amount);

        var doMecanico = geradas.First(c => c.UserId == banco.MecanicoId);
        Assert.Equal(30m, doMecanico.Amount);
    }

    [Fact]
    public async Task Sem_percentual_em_lugar_nenhum_nao_inventa_comissao()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var semPercentual = new AppUser
        {
            TenantId = banco.TenantId,
            Name = "Mecânico Sem Acordo",
            Email = "sem@mare.local",
            Role = UserRole.Mechanic,
            IsActive = true,
            PasswordHash = "hash",
        };
        db.AppUsers.Add(semPercentual);

        var os = banco.OsEntregue(db, 2106, 500m, Entrega, mecanicoId: semPercentual.Id);
        await db.SaveChangesAsync();

        s.Porta.Itens[os.Id] = [FinanceiroBanco.Item("Troca da embreagem", 500m)];

        var geradas = await s.Comissoes.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Sistema", default);
        Assert.Empty(geradas);
    }

    [Fact]
    public async Task Geracao_e_idempotente_por_item()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = banco.OsEntregue(db, 2107, 300m, Entrega);
        await db.SaveChangesAsync();

        var item = FinanceiroBanco.Item("Troca de óleo", 300m);
        s.Porta.Itens[os.Id] = [item];

        var primeira = await s.Comissoes.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Sistema", default);
        await s.Uow.CommitAsync(default);
        Assert.Single(primeira);

        var segunda = await s.Comissoes.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Sistema", default);
        Assert.Empty(segunda);
        Assert.Equal(1, await db.Commissions.CountAsync());
    }

    [Fact]
    public async Task Os_nao_entregue_nao_gera_comissao()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 2108, 300m);
        await db.SaveChangesAsync();
        s.Porta.Itens[os.Id] = [FinanceiroBanco.Item("Troca de óleo", 300m)];

        var geradas = await s.Comissoes.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Sistema", default);
        Assert.Empty(geradas);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Comissao_exige_as_duas_flags(bool financeiro, bool comissao)
    {
        using var banco = new FinanceiroBanco(cfg =>
        {
            cfg.FinanceEnabled = financeiro;
            cfg.CommissionEnabled = comissao;
        });
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = banco.OsEntregue(db, 2109, 300m, Entrega);
        await db.SaveChangesAsync();
        s.Porta.Itens[os.Id] = [FinanceiroBanco.Item("Troca de óleo", 300m)];

        var geradas = await s.Comissoes.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Sistema", default);
        Assert.Empty(geradas);
    }

    // ═════════════════════════ Consulta e fechamento ═════════════════════════

    [Fact]
    public async Task Consulta_agrupa_por_mecanico_e_soma_por_situacao()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = banco.OsEntregue(db, 2110, 1000m, Entrega);
        await db.SaveChangesAsync();

        s.Porta.Itens[os.Id] =
        [
            FinanceiroBanco.Item("Serviço A", 400m),
            FinanceiroBanco.Item("Serviço B", 600m),
        ];
        await s.Comissoes.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Sistema", default);
        await s.Uow.CommitAsync(default);

        var periodo = await s.Comissoes.ConsultarAsync(banco.TenantId, "2026-12", null, default);

        Assert.Equal("2026-12", periodo.Periodo);
        Assert.Equal("dezembro de 2026", periodo.PeriodoRotulo);
        Assert.Equal(2, periodo.Linhas.Count);
        Assert.Single(periodo.PorMecanico);
        Assert.Equal(100m, periodo.Total);
        Assert.Equal(100m, periodo.Pendente);
        Assert.Equal(0m, periodo.Pago);
        Assert.Equal("Mecânico Teste", periodo.PorMecanico[0].Nome);
        Assert.Equal(1000m, periodo.PorMecanico[0].Base);
        Assert.Equal(2110, periodo.Linhas[0].OsNumero);
        Assert.True(periodo.ComissaoLigada);
    }

    [Fact]
    public async Task Periodo_invalido_cai_no_mes_corrente()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var periodo = await s.Comissoes.ConsultarAsync(banco.TenantId, "dezembro", null, default);
        Assert.Equal(Commission.PeriodoDe(DateTime.UtcNow), periodo.Periodo);
    }

    [Fact]
    public async Task Fechamento_avanca_pending_para_approved_e_depois_para_paid()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsEntregue(db, 2111, 500m, Entrega);
        await db.SaveChangesAsync();
        s.Porta.Itens[os.Id] = [FinanceiroBanco.Item("Serviço", 500m)];
        await s.Comissoes.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Sistema", default);
        await s.Uow.CommitAsync(default);

        var (aprovadas, erro) = await s.Comissoes.FecharAsync(banco.TenantId, "2026-12", null,
            CommissionStatus.Approved, banco.GerenteId, "Gerente", default);
        Assert.Null(erro);
        Assert.Equal(1, aprovadas);

        var linha = await db.Commissions.FirstAsync();
        Assert.Equal(CommissionStatus.Approved, linha.Status);
        Assert.Equal(banco.GerenteId, linha.ClosedById);
        Assert.Null(linha.PaidAt);

        var (pagas, _) = await s.Comissoes.FecharAsync(banco.TenantId, "2026-12", null,
            CommissionStatus.Paid, banco.GerenteId, "Gerente", default);
        Assert.Equal(1, pagas);
        Assert.Equal(CommissionStatus.Paid, linha.Status);
        Assert.NotNull(linha.PaidAt);
    }

    [Fact]
    public async Task Pagar_sem_aprovar_nao_mexe_em_nada()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsEntregue(db, 2112, 500m, Entrega);
        await db.SaveChangesAsync();
        s.Porta.Itens[os.Id] = [FinanceiroBanco.Item("Serviço", 500m)];
        await s.Comissoes.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Sistema", default);
        await s.Uow.CommitAsync(default);

        var (afetadas, erro) = await s.Comissoes.FecharAsync(banco.TenantId, "2026-12", null,
            CommissionStatus.Paid, banco.GerenteId, "Gerente", default);

        Assert.Equal(0, afetadas);
        Assert.Equal(CodigosDoFinanceiro.OperacaoInvalida, erro!.Code);
        Assert.Equal(CommissionStatus.Pending, (await db.Commissions.FirstAsync()).Status);
    }

    [Theory]
    [InlineData("2026-13")]
    [InlineData("26-12")]
    [InlineData("")]
    public async Task Fechamento_recusa_periodo_invalido(string periodo)
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var (_, erro) = await s.Comissoes.FecharAsync(banco.TenantId, periodo, null,
            CommissionStatus.Approved, banco.GerenteId, "Gerente", default);
        Assert.Equal(CodigosDoFinanceiro.Validacao, erro!.Code);
    }

    [Fact]
    public async Task Fechamento_recusa_voltar_para_pendente()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var (_, erro) = await s.Comissoes.FecharAsync(banco.TenantId, "2026-12", null,
            CommissionStatus.Pending, banco.GerenteId, "Gerente", default);
        Assert.Equal(CodigosDoFinanceiro.Validacao, erro!.Code);
    }

    // ═════════════════════════ Job ═════════════════════════

    [Fact]
    public async Task Job_gera_as_comissoes_das_entregas_recentes()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var recente = banco.OsEntregue(db, 2201, 500m, DateTime.UtcNow.AddDays(-1));
        var antiga = banco.OsEntregue(db, 2202, 500m, DateTime.UtcNow.AddDays(-30));
        await db.SaveChangesAsync();

        s.Porta.Itens[recente.Id] = [FinanceiroBanco.Item("Serviço recente", 500m)];
        s.Porta.Itens[antiga.Id] = [FinanceiroBanco.Item("Serviço antigo", 500m)];

        var job = new CommissionGenerationJob(db, s.Uow, s.Comissoes, NullLogger<CommissionGenerationJob>.Instance);
        Assert.Equal("finance.commission_generation", job.Key);
        await job.RunAsync(banco.TenantId, DateTime.UtcNow, default);

        // Só a entrega dentro da janela de 7 dias: a antiga não vai mais ganhar comissão.
        Assert.Equal(1, await db.Commissions.CountAsync());
        Assert.Equal(recente.Id, (await db.Commissions.FirstAsync()).ServiceOrderId);

        // Segundo tick não duplica.
        await job.RunAsync(banco.TenantId, DateTime.UtcNow, default);
        Assert.Equal(1, await db.Commissions.CountAsync());
    }
}
