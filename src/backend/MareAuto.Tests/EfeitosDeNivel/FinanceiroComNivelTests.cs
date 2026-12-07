using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Services.NiveisEquipe;
using MareAuto.Tests.Financeiro;

namespace MareAuto.Tests.EfeitosDeNivel;

/// <summary>
/// Comissão por nível (NIVEIS §3.3): o percentual do degrau <b>SOMA</b> ao do serviço (ou ao padrão
/// do mecânico), nunca substitui, e só existe com Financeiro e Comissão ligados.
/// </summary>
public class FinanceiroComNivelTests
{
    private static readonly DateTime Entrega = new(2026, 12, 3, 14, 0, 0, DateTimeKind.Utc);

    private static string PeriodoDaEntrega => Commission.PeriodoDe(Entrega);

    [Fact]
    public async Task Modulo_desligado_a_comissao_e_so_a_do_mecanico()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        using (var semTenant = banco.NovoSemTenant())
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);

        var os = banco.OsEntregue(db, 3101, 600m, Entrega);
        await db.SaveChangesAsync();
        s.Porta.Itens[os.Id] = [FinanceiroBanco.Item("Troca de óleo e filtro", 600m)];

        var geradas = await s.Comissoes.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Sistema", default);

        var linha = Assert.Single(geradas);
        Assert.Equal(10m, linha.Percent);
        Assert.Equal(60m, linha.Amount);
    }

    [Fact]
    public async Task Percentual_do_nivel_soma_ao_do_mecanico()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        using (var semTenant = banco.NovoSemTenant())
        {
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.LigarAsync(semTenant, banco.TenantId);
            // Nenhum degrau padrão concede comissão (é dinheiro): quem configura é o dono.
            await NiveisDeTeste.AjustarEfeitosAsync(semTenant, banco.TenantId,
                NiveisEquipeSeedDefaults.NomeMecanicoII,
                new EfeitosDoNivel(ComissaoPercentual: 2m, LimiteDeDesconto: 10m,
                    PodeMarcarProntoSemConferencia: true, PesoNaAtribuicao: 20));
            await NiveisDeTeste.PromoverAsync(semTenant, banco.TenantId, banco.MecanicoId,
                NiveisEquipeSeedDefaults.NomeMecanicoII);
        }

        var os = banco.OsEntregue(db, 3102, 600m, Entrega);
        await db.SaveChangesAsync();
        s.Porta.Itens[os.Id] = [FinanceiroBanco.Item("Troca de óleo e filtro", 600m)];

        var geradas = await s.Comissoes.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Sistema", default);

        var linha = Assert.Single(geradas);
        // SOMA: 10 % do mecânico + 2 p.p. do nível = 12 %. Não substitui por 2 %.
        Assert.Equal(12m, linha.Percent);
        Assert.Equal(72m, linha.Amount);
    }

    [Fact]
    public async Task Percentual_do_nivel_soma_ao_do_catalogo_que_ja_sobrepoe_o_do_mecanico()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        using (var semTenant = banco.NovoSemTenant())
        {
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.LigarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.AjustarEfeitosAsync(semTenant, banco.TenantId,
                NiveisEquipeSeedDefaults.NomeEspecialista,
                new EfeitosDoNivel(3m, 15m, true, 30));
            await NiveisDeTeste.PromoverAsync(semTenant, banco.TenantId, banco.MecanicoId,
                NiveisEquipeSeedDefaults.NomeEspecialista);
        }

        var catalogoId = banco.ServicoDeCatalogo(db, "Retífica do cabeçote", comissaoPercent: 20m);
        var os = banco.OsEntregue(db, 3103, 1000m, Entrega);
        await db.SaveChangesAsync();
        s.Porta.Itens[os.Id] = [FinanceiroBanco.Item("Retífica do cabeçote", 1000m, catalogoId: catalogoId)];

        var geradas = await s.Comissoes.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Sistema", default);

        var linha = Assert.Single(geradas);
        Assert.Equal(23m, linha.Percent);
        Assert.Equal(230m, linha.Amount);
    }

    [Fact]
    public async Task Comissao_desligada_nao_gera_linha_nem_com_nivel_configurado()
    {
        using var banco = new FinanceiroBanco(s => s.CommissionEnabled = false);
        using var db = banco.Novo();
        var s = banco.Montar(db);

        using (var semTenant = banco.NovoSemTenant())
        {
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.LigarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.AjustarEfeitosAsync(semTenant, banco.TenantId,
                NiveisEquipeSeedDefaults.NomeMecanicoII, new EfeitosDoNivel(5m, 10m, true, 20));
            await NiveisDeTeste.PromoverAsync(semTenant, banco.TenantId, banco.MecanicoId,
                NiveisEquipeSeedDefaults.NomeMecanicoII);
        }

        var os = banco.OsEntregue(db, 3104, 600m, Entrega);
        await db.SaveChangesAsync();
        s.Porta.Itens[os.Id] = [FinanceiroBanco.Item("Troca de óleo e filtro", 600m)];

        var geradas = await s.Comissoes.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Sistema", default);

        Assert.Empty(geradas);
    }

    [Fact]
    public async Task Fechamento_mostra_o_nivel_e_o_acrescimo_para_explicar_o_percentual()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        using (var semTenant = banco.NovoSemTenant())
        {
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.LigarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.AjustarEfeitosAsync(semTenant, banco.TenantId,
                NiveisEquipeSeedDefaults.NomeMecanicoII, new EfeitosDoNivel(2m, 10m, true, 20));
            await NiveisDeTeste.PromoverAsync(semTenant, banco.TenantId, banco.MecanicoId,
                NiveisEquipeSeedDefaults.NomeMecanicoII);
        }

        var os = banco.OsEntregue(db, 3105, 600m, Entrega);
        await db.SaveChangesAsync();
        s.Porta.Itens[os.Id] = [FinanceiroBanco.Item("Troca de óleo e filtro", 600m)];

        await s.Comissoes.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Sistema", default);
        await s.Uow.CommitAsync(default);

        var periodo = await s.Comissoes.ConsultarAsync(banco.TenantId, PeriodoDaEntrega, null, default);

        var mecanico = Assert.Single(periodo.PorMecanico);
        Assert.Equal(NiveisEquipeSeedDefaults.NomeMecanicoII, mecanico.NivelNome);
        Assert.Equal(2m, mecanico.AcrescimoDoNivelPercentual);
    }

    [Fact]
    public async Task Fechamento_sem_modulo_nao_inventa_nivel_nem_acrescimo()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        using (var semTenant = banco.NovoSemTenant())
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);

        var os = banco.OsEntregue(db, 3106, 600m, Entrega);
        await db.SaveChangesAsync();
        s.Porta.Itens[os.Id] = [FinanceiroBanco.Item("Troca de óleo e filtro", 600m)];

        await s.Comissoes.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Sistema", default);
        await s.Uow.CommitAsync(default);

        var periodo = await s.Comissoes.ConsultarAsync(banco.TenantId, PeriodoDaEntrega, null, default);

        var mecanico = Assert.Single(periodo.PorMecanico);
        Assert.Null(mecanico.NivelNome);
        Assert.Null(mecanico.AcrescimoDoNivelPercentual);
    }
}
