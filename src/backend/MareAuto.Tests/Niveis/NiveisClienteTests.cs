using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Niveis;
using MareAuto.Infrastructure.Services.Niveis.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Niveis;

/// <summary>
/// O lado CLIENTE dos níveis (NIVEIS §1 e §2). O que está travado aqui é o que não pode mudar sem
/// alguém decidir de novo:
///
/// <list type="number">
///   <item><b>Cliente+ não é degrau</b> (§2): a escada é Cliente → Prata → Ouro, e a marca é outra
///     coisa que convive com qualquer degrau.</item>
///   <item><b>Subir é imediato, cair espera 60 dias</b> (§1.3).</item>
///   <item><b>Manual ganha do automático, nos dois sentidos</b> (§2.3): marca posta na mão nenhum
///     worker tira, e desmarcada na mão não volta nem quando a condição bate.</item>
///   <item><b>Benefício de duas fontes é o melhor dos dois, nunca a soma</b> (§2.4).</item>
///   <item><b>Queda nunca fala com o cliente</b> (§1.6 e §2.6).</item>
///   <item><b>Campo de módulo desligado não entra na conta</b> (§1.2) — e a regra padrão também não
///     o usa, senão a escada inteira travaria no degrau base.</item>
/// </list>
/// </summary>
public class NiveisClienteTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static DateTime Agora => NiveisClienteBanco.Agora;

    // ───────────────────────── Métricas (NIVEIS §1.2) ─────────────────────────

    [Fact]
    public async Task Metricas_contam_so_ordem_entregue_dentro_da_janela_de_12_meses()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();

        var clienteId = banco.CriarCliente(db);
        var veiculoId = banco.CriarVeiculo(db, clienteId);

        banco.CriarOsEntregue(db, clienteId, veiculoId, mesesAtras: 2, total: 1_000m);
        banco.CriarOsEntregue(db, clienteId, veiculoId, mesesAtras: 6, total: 500m);
        // Fora da janela: entrou no "tempo de casa", não no gasto nem na contagem.
        banco.CriarOsEntregue(db, clienteId, veiculoId, mesesAtras: 13, total: 9_000m);
        // Aberta: não é serviço entregue.
        banco.CriarOsAberta(db, clienteId, veiculoId);

        var m = await banco.Calculadora(db).CalcularUmAsync(banco.TenantId, clienteId, financeiro: false, Agora, Ct);

        Assert.Equal(2, m.Servicos12m);
        Assert.Equal(1_500m, m.ValorGasto12m);
        Assert.Equal(13, m.TempoDeCasaMeses);
    }

    [Fact]
    public async Task Gasto_usa_o_total_da_os_sem_financeiro_e_o_recebido_com_financeiro()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();

        var clienteId = banco.CriarCliente(db);
        var veiculoId = banco.CriarVeiculo(db, clienteId);
        banco.CriarOsEntregue(db, clienteId, veiculoId, mesesAtras: 1, total: 1_000m, pago: 400m);

        var calc = banco.Calculadora(db);

        var semFinanceiro = await calc.CalcularUmAsync(banco.TenantId, clienteId, financeiro: false, Agora, Ct);
        Assert.Equal(1_000m, semFinanceiro.ValorGasto12m);

        var comFinanceiro = await calc.CalcularUmAsync(banco.TenantId, clienteId, financeiro: true, Agora, Ct);
        Assert.Equal(400m, comFinanceiro.ValorGasto12m);
    }

    [Fact]
    public async Task Veiculo_vendido_nao_conta_como_veiculo_ativo()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();

        var clienteId = banco.CriarCliente(db);
        banco.CriarVeiculo(db, clienteId);
        banco.CriarVeiculo(db, clienteId, VehicleStatus.Sold);

        var m = await banco.Calculadora(db).CalcularUmAsync(banco.TenantId, clienteId, financeiro: false, Agora, Ct);

        Assert.Equal(1, m.VeiculosAtivos);
    }

    [Fact]
    public async Task Aderencia_preventiva_e_a_porcentagem_em_dia_e_fica_nula_sem_plano()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();

        var semPlano = banco.CriarCliente(db, "Sem plano");
        banco.CriarVeiculo(db, semPlano);

        var comPlano = banco.CriarCliente(db, "Com plano");
        var veiculoId = banco.CriarVeiculo(db, comPlano);
        banco.CriarPlano(db, veiculoId, PlanStatus.Ok);
        banco.CriarPlano(db, veiculoId, PlanStatus.DueSoon);
        banco.CriarPlano(db, veiculoId, PlanStatus.Overdue);
        banco.CriarPlano(db, veiculoId, PlanStatus.NoRecord);

        var todas = await banco.Calculadora(db).CalcularAsync(banco.TenantId, financeiro: false, Agora, null, Ct);

        // Ok e DueSoon estão em dia; Overdue atrasou e NoRecord nunca foi medido.
        Assert.Equal(50, todas[comPlano].AderenciaPreventiva);
        // Cliente sem plano não tem aderência 0%: ele não foi medido, e 0% o reprovaria em "≥ 70%".
        Assert.Null(todas[semPlano].AderenciaPreventiva);
    }

    [Fact]
    public async Task Nps_medio_sai_das_respostas_e_fica_nulo_sem_resposta()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();

        var clienteId = banco.CriarCliente(db);
        var veiculoId = banco.CriarVeiculo(db, clienteId);
        var os1 = banco.CriarOsEntregue(db, clienteId, veiculoId, mesesAtras: 1);
        var os2 = banco.CriarOsEntregue(db, clienteId, veiculoId, mesesAtras: 2);
        banco.CriarPesquisaRespondida(db, os1, clienteId, nota: 10, mesesAtras: 1);
        banco.CriarPesquisaRespondida(db, os2, clienteId, nota: 9, mesesAtras: 2);

        var mudo = banco.CriarCliente(db, "Nunca respondeu");

        var todas = await banco.Calculadora(db).CalcularAsync(banco.TenantId, financeiro: false, Agora, null, Ct);

        Assert.Equal(9.5m, todas[clienteId].NpsMedio);
        Assert.Null(todas[mudo].NpsMedio);
    }

    [Fact]
    public async Task Indicacao_so_conta_quando_o_indicado_teve_ordem_entregue()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();

        var indicador = banco.CriarCliente(db, "Indicador");

        var converteu = banco.CriarCliente(db, "Converteu", indicadoPor: indicador);
        var veiculoId = banco.CriarVeiculo(db, converteu);
        banco.CriarOsEntregue(db, converteu, veiculoId, mesesAtras: 1);

        // Indicado que nunca voltou: não é indicação CONVERTIDA.
        banco.CriarCliente(db, "Só cadastrou", indicadoPor: indicador);

        var todas = await banco.Calculadora(db).CalcularAsync(banco.TenantId, financeiro: false, Agora, null, Ct);

        Assert.Equal(1, todas[indicador].IndicacoesConvertidas);
    }

    [Fact]
    public async Task Inadimplencia_so_existe_com_o_financeiro_ligado()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();

        var clienteId = banco.CriarCliente(db);
        var veiculoId = banco.CriarVeiculo(db, clienteId);
        var osId = banco.CriarOsEntregue(db, clienteId, veiculoId, mesesAtras: 1);
        banco.CriarRecebivel(db, clienteId, osId, ReceivableStatus.Overdue);

        var calc = banco.Calculadora(db);

        var semFinanceiro = await calc.CalcularUmAsync(banco.TenantId, clienteId, financeiro: false, Agora, Ct);
        Assert.False(semFinanceiro.Inadimplente);

        var comFinanceiro = await calc.CalcularUmAsync(banco.TenantId, clienteId, financeiro: true, Agora, Ct);
        Assert.True(comFinanceiro.Inadimplente);
    }

    [Fact]
    public void Campo_de_modulo_desligado_nao_entra_no_dicionario_da_regra()
    {
        var m = new MetricasDeCliente(1_000m, 5, 24, 2, 80, 9.5m, 1, Inadimplente: false);

        var tudoLigado = m.ParaRegra(financeiro: true, pesquisa: true);
        Assert.True(tudoLigado.ContainsKey(CamposDeMetrica.Inadimplente));
        Assert.True(tudoLigado.ContainsKey(CamposDeMetrica.NpsMedio));

        // É isto que mantém o cálculo de pé sem Financeiro e sem Pesquisa: o avaliador trata campo
        // ausente como condição falsa, e não como erro (NIVEIS §1.2).
        var tudoDesligado = m.ParaRegra(financeiro: false, pesquisa: false);
        Assert.False(tudoDesligado.ContainsKey(CamposDeMetrica.Inadimplente));
        Assert.False(tudoDesligado.ContainsKey(CamposDeMetrica.NpsMedio));
        Assert.True(tudoDesligado.ContainsKey(CamposDeMetrica.Servicos12m));
    }

    [Fact]
    public void Catalogo_de_metricas_esconde_o_que_a_oficina_nao_pode_medir()
    {
        var comTudo = CalculadoraDeMetricas.CamposValidos(financeiro: true, pesquisa: true);
        Assert.Contains(CamposDeMetrica.Inadimplente, comTudo);

        var semNada = CalculadoraDeMetricas.CamposValidos(financeiro: false, pesquisa: false);
        Assert.DoesNotContain(CamposDeMetrica.Inadimplente, semNada);
        Assert.DoesNotContain(CamposDeMetrica.NpsMedio, semNada);
    }

    // ───────────────────────── Seed padrão (NIVEIS §1.3 e §2.2) ─────────────────────────

    [Fact]
    public void Escada_padrao_tem_tres_degraus_e_nenhum_chamado_Cliente_mais()
    {
        var escada = NiveisClienteSeedDefaults.Escada(Guid.CreateVersion7(), financeiro: true, pesquisa: true);

        Assert.Equal(3, escada.Count);
        Assert.Equal(
            [NiveisClienteSeedDefaults.NomeBase, NiveisClienteSeedDefaults.NomePrata, NiveisClienteSeedDefaults.NomeOuro],
            escada.OrderBy(t => t.Order).Select(t => t.Name));

        // A decisão 8 de NIVEIS: "Cliente+" saiu da escada e virou marca à parte.
        Assert.DoesNotContain(escada, t => t.Name.Contains('+'));
    }

    [Fact]
    public void Degrau_base_nasce_sem_regra_porque_e_todo_mundo()
    {
        var escada = NiveisClienteSeedDefaults.Escada(Guid.CreateVersion7(), financeiro: true, pesquisa: true);
        var baseDaEscada = escada.Single(t => t.Order == CustomerTier.OrdemBase);

        Assert.True(baseDaEscada.EhBase);
        Assert.True(baseDaEscada.IsDefault);
        Assert.False(RegrasDeNivel.Bate(baseDaEscada.RulesJson, new Dictionary<string, object?>()));
    }

    [Fact]
    public void Regra_padrao_nao_usa_inadimplente_quando_o_financeiro_esta_desligado()
    {
        // A armadilha: o avaliador trata campo ausente como FALSO, então `inadimplente = false`
        // dentro de um grupo "e" numa oficina sem Financeiro travaria a escada no degrau base — e o
        // Financeiro nasce desligado, então esse seria o caso comum.
        var semFinanceiro = NiveisClienteSeedDefaults.Escada(Guid.CreateVersion7(), financeiro: false, pesquisa: true);
        var prata = semFinanceiro.Single(t => t.Order == 2);

        var metricas = new Dictionary<string, object?>
        {
            [CamposDeMetrica.Servicos12m] = 3,
            [CamposDeMetrica.ValorGasto12m] = 0m,
        };
        Assert.True(RegrasDeNivel.Bate(prata.RulesJson, metricas));

        // Com o Financeiro ligado a condição volta, e aí ela é medível.
        var comFinanceiro = NiveisClienteSeedDefaults.Escada(Guid.CreateVersion7(), financeiro: true, pesquisa: true);
        var prataMedida = comFinanceiro.Single(t => t.Order == 2);
        Assert.False(RegrasDeNivel.Bate(prataMedida.RulesJson, metricas));

        metricas[CamposDeMetrica.Inadimplente] = false;
        Assert.True(RegrasDeNivel.Bate(prataMedida.RulesJson, metricas));
    }

    [Fact]
    public void Regra_padrao_e_gravavel_em_qualquer_combinacao_de_modulos()
    {
        foreach (var (financeiro, pesquisa) in new[] { (true, true), (true, false), (false, true), (false, false) })
        {
            var campos = CalculadoraDeMetricas.CamposValidos(financeiro, pesquisa);
            foreach (var degrau in NiveisClienteSeedDefaults.Escada(Guid.CreateVersion7(), financeiro, pesquisa)
                         .Where(t => !t.EhBase))
            {
                var conferencia = RegrasDeNivel.ConferirJson(degrau.RulesJson, campos);
                Assert.True(conferencia.Ok, $"{degrau.Name} ({financeiro}/{pesquisa}): {conferencia.Erro}");
            }
        }
    }

    [Fact]
    public async Task Marca_Cliente_mais_nasce_desligada_manual_e_sem_regra()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();

        var vip = await banco.Servico(db).VipAsync(banco.TenantId, rastrear: false, Ct);

        Assert.False(vip.Enabled);
        Assert.False(vip.AutomaticEnabled);
        Assert.False(vip.AnnounceToCustomer);
        Assert.Equal(CustomerVipSettings.NomePadrao, vip.Name);
        Assert.Equal(CustomerTier.CarenciaPadraoEmDias, vip.GraceDays);
        // Regra vazia não bate: ligar o automático sem escrever a condição não marca ninguém.
        Assert.False(RegrasDeNivel.Bate(vip.RulesJson, new Dictionary<string, object?> { ["servicos12m"] = 99 }));
    }

    [Fact]
    public async Task Escada_e_marca_nascem_na_primeira_leitura_sem_depender_de_seed()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();

        var servico = banco.Servico(db);
        var escada = await servico.EscadaAsync(banco.TenantId, rastrear: false, Ct);
        await servico.VipAsync(banco.TenantId, rastrear: false, Ct);

        Assert.Equal(3, escada.Count);
        // Pega-ou-cria: a segunda leitura não duplica.
        var denovo = await servico.EscadaAsync(banco.TenantId, rastrear: false, Ct);
        Assert.Equal(3, denovo.Count);
        Assert.Single(db.CustomerVipSettings.IgnoreQueryFilters().Where(v => v.TenantId == banco.TenantId));
    }

    // ───────────────────────── Classificação e carência ─────────────────────────

    [Fact]
    public async Task Modulo_desligado_nao_calcula_nada()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();

        banco.ClienteDePrata(db);

        var mudancas = await banco.Servico(db).RecalcularAsync(banco.TenantId, Agora, Ct);

        Assert.Equal(0, mudancas);
        Assert.Empty(db.CustomerTierStates.IgnoreQueryFilters());
    }

    [Fact]
    public async Task Cliente_que_bate_a_regra_cai_no_degrau_certo_e_o_novo_fica_na_base()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        var (prataId, _) = banco.ClienteDePrata(db);
        var novoId = banco.CriarCliente(db, "Chegou hoje");

        var servico = banco.Servico(db);
        await servico.RecalcularAsync(banco.TenantId, Agora, Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        var escada = await servico.EscadaAsync(banco.TenantId, rastrear: false, Ct);
        var prata = escada.Single(t => t.Order == 2);
        var baseDaEscada = escada.Single(t => t.EhBase);

        Assert.Equal(prata.Id, Estado(db, prataId).TierId);
        Assert.Equal(baseDaEscada.Id, Estado(db, novoId).TierId);
    }

    [Fact]
    public async Task Primeira_classificacao_nao_publica_aviso_de_subida()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        banco.ClienteDePrata(db);

        var uow = new UowDeNiveis(db);
        await banco.Servico(db).RecalcularAsync(banco.TenantId, Agora, Ct);
        await uow.CommitAsync(Ct);

        // Ligar o módulo numa oficina com clientes antigos não é "todo mundo subiu de nível": seriam
        // centenas de avisos no mesmo minuto, e ninguém subiu — o sistema só passou a medir.
        Assert.Empty(uow.De(NiveisClienteEventKeys.TierUp));
        // Mas o histórico registra a classificação, para a ficha explicar de onde veio o selo.
        Assert.Single(db.CustomerTierHistory.IgnoreQueryFilters().Where(h => h.Kind == CustomerTierHistory.TipoDegrau));
    }

    [Fact]
    public async Task Subida_e_imediata_e_publica_tier_up()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        var clienteId = banco.CriarCliente(db);
        var veiculoId = banco.CriarVeiculo(db, clienteId);

        var servico = banco.Servico(db);
        await servico.RecalcularAsync(banco.TenantId, Agora, Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        // Agora ele passa a bater Prata.
        for (var i = 1; i <= 3; i++) banco.CriarOsEntregue(db, clienteId, veiculoId, mesesAtras: i, total: 400m);

        var uow = new UowDeNiveis(db);
        var mudancas = await servico.RecalcularAsync(banco.TenantId, Agora, Ct);
        await uow.CommitAsync(Ct);

        Assert.Equal(1, mudancas);
        var prata = (await servico.EscadaAsync(banco.TenantId, rastrear: false, Ct)).Single(t => t.Order == 2);
        Assert.Equal(prata.Id, Estado(db, clienteId).TierId);

        var evento = Assert.Single(uow.De(NiveisClienteEventKeys.TierUp));
        Assert.Equal(clienteId, evento.EntityId);
    }

    [Fact]
    public async Task Queda_espera_a_carencia_de_60_dias()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        var clienteId = banco.CriarCliente(db);
        var veiculoId = banco.CriarVeiculo(db, clienteId);
        // Três serviços, todos com 10 meses: hoje batem Prata; daqui a três meses saem da janela.
        for (var i = 0; i < 3; i++) banco.CriarOsEntregue(db, clienteId, veiculoId, mesesAtras: 10, total: 400m);

        var servico = banco.Servico(db);
        await servico.RecalcularAsync(banco.TenantId, Agora, Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        var escada = await servico.EscadaAsync(banco.TenantId, rastrear: false, Ct);
        var prata = escada.Single(t => t.Order == 2);
        var baseDaEscada = escada.Single(t => t.EhBase);
        Assert.Equal(prata.Id, Estado(db, clienteId).TierId);

        // Primeiro recálculo FORA da regra (as ordens saíram da janela): não cai, só começa a contar.
        var foraDaRegra = Agora.AddMonths(3);
        var uowPrimeiro = new UowDeNiveis(db);
        await servico.RecalcularAsync(banco.TenantId, foraDaRegra, Ct);
        await uowPrimeiro.CommitAsync(Ct);

        var depoisDoPrimeiro = Estado(db, clienteId);
        Assert.Equal(prata.Id, depoisDoPrimeiro.TierId);
        Assert.NotNull(depoisDoPrimeiro.OutOfRuleSince);
        Assert.Empty(uowPrimeiro.De(NiveisClienteEventKeys.TierDown));

        // Dentro da carência (59 dias): ainda não cai. Quem passou um mês sem vir não perde o selo.
        await servico.RecalcularAsync(banco.TenantId, foraDaRegra.AddDays(59), Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);
        Assert.Equal(prata.Id, Estado(db, clienteId).TierId);

        // Passados os 60 dias, cai.
        var uowQueda = new UowDeNiveis(db);
        await servico.RecalcularAsync(banco.TenantId, foraDaRegra.AddDays(61), Ct);
        await uowQueda.CommitAsync(Ct);

        var caiu = Estado(db, clienteId);
        Assert.Equal(baseDaEscada.Id, caiu.TierId);
        Assert.Null(caiu.OutOfRuleSince);
        Assert.Single(uowQueda.De(NiveisClienteEventKeys.TierDown));
    }

    [Fact]
    public async Task Queda_nunca_fala_com_o_cliente_e_subida_so_fala_com_o_beneficio_ligado()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        var clienteId = banco.CriarCliente(db);
        var veiculoId = banco.CriarVeiculo(db, clienteId);

        var servico = banco.Servico(db);
        await servico.RecalcularAsync(banco.TenantId, Agora, Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        for (var i = 1; i <= 3; i++) banco.CriarOsEntregue(db, clienteId, veiculoId, mesesAtras: i, total: 400m);

        // Sem "avisar subida" no degrau: o evento sai sem cliente, então o despachante não tem a quem
        // mandar WhatsApp — e o sino da equipe continua funcionando.
        var uowCalado = new UowDeNiveis(db);
        await servico.RecalcularAsync(banco.TenantId, Agora, Ct);
        await uowCalado.CommitAsync(Ct);
        Assert.Null(Assert.Single(uowCalado.De(NiveisClienteEventKeys.TierUp)).CustomerId);

        // Liga o aviso no degrau Ouro e faz o cliente chegar lá.
        var escada = await servico.EscadaAsync(banco.TenantId, rastrear: true, Ct);
        var ouro = escada.Single(t => t.Order == 3);
        ouro.BenefitsJson = BeneficiosDeNivel.Gravar(new BeneficiosDeNivel { AvisarSubida = true });
        // Regra do Ouro que o teste consegue cumprir: 6 serviços e 1 veículo não basta — usa a
        // aderência, que é o outro lado do "ou".
        await db.SaveChangesAsync(Ct);

        for (var i = 4; i <= 6; i++) banco.CriarOsEntregue(db, clienteId, veiculoId, mesesAtras: i, total: 400m);
        banco.CriarPlano(db, veiculoId, PlanStatus.Ok);
        var osComNota = banco.CriarOsEntregue(db, clienteId, veiculoId, mesesAtras: 7, total: 400m);
        banco.CriarPesquisaRespondida(db, osComNota, clienteId, nota: 10, mesesAtras: 7);

        var uowAvisa = new UowDeNiveis(db);
        await servico.RecalcularAsync(banco.TenantId, Agora, Ct);
        await uowAvisa.CommitAsync(Ct);

        var subiu = Assert.Single(uowAvisa.De(NiveisClienteEventKeys.TierUp));
        Assert.Equal(clienteId, subiu.CustomerId);
    }

    [Fact]
    public async Task Recalculo_e_idempotente_no_mesmo_dia()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        banco.ClienteDePrata(db);

        var servico = banco.Servico(db);
        var primeiro = await servico.RecalcularAsync(banco.TenantId, Agora, Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        var uow = new UowDeNiveis(db);
        var segundo = await servico.RecalcularAsync(banco.TenantId, Agora, Ct);
        await uow.CommitAsync(Ct);

        Assert.Equal(1, primeiro);
        Assert.Equal(0, segundo);
        Assert.Empty(uow.Eventos);
        Assert.Single(db.CustomerTierHistory.IgnoreQueryFilters());
    }

    [Fact]
    public async Task Recalculo_de_uma_oficina_nao_mexe_na_outra()
    {
        using var banco = new NiveisClienteBanco();

        // As duas oficinas são semeadas SEM recorte: o `ICurrentTenant` da fixture é um só, então
        // manter dois contextos recortados abertos ao mesmo tempo trocaria o tenant do primeiro pelas
        // costas (e o AppDbContext acusa, com razão, escrita cruzada de tenant).
        using (var semTenant = banco.NovoSemTenant())
        {
            banco.LigarNiveis(semTenant);
            banco.LigarNiveis(semTenant, tenantId: banco.OutroTenantId);
            banco.ClienteDePrata(semTenant);

            var vizinho = banco.CriarCliente(semTenant, "Do vizinho", tenantId: banco.OutroTenantId);
            banco.CriarVeiculo(semTenant, vizinho, tenantId: banco.OutroTenantId);
        }

        using (var db = banco.Novo())
        {
            await banco.Servico(db).RecalcularAsync(banco.TenantId, Agora, Ct);
            await new UowDeNiveis(db).CommitAsync(Ct);
        }

        using var leitura = banco.NovoSemTenant();

        var estados = leitura.CustomerTierStates.IgnoreQueryFilters().ToList();
        Assert.NotEmpty(estados);
        Assert.All(estados, e => Assert.Equal(banco.TenantId, e.TenantId));
        // E a escada do vizinho nem nasceu: recalcular uma oficina não semeia a outra.
        Assert.Empty(leitura.CustomerTiers.IgnoreQueryFilters().Where(t => t.TenantId == banco.OutroTenantId));
    }

    // ───────────────────────── Override manual do degrau ─────────────────────────

    [Fact]
    public async Task Degrau_fixado_na_mao_vence_o_calculo_e_grava_historico_e_auditoria()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        var clienteId = banco.CriarCliente(db, "Amigo do dono");
        banco.CriarVeiculo(db, clienteId);

        var servico = banco.Servico(db);
        await servico.RecalcularAsync(banco.TenantId, Agora, Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        var ouro = (await servico.EscadaAsync(banco.TenantId, rastrear: false, Ct)).Single(t => t.Order == 3);

        var r = await servico.FixarDegrauAsync(
            banco.TenantId, clienteId, ouro.Id, "Cliente de dez anos, a conta ainda não alcançou",
            null, banco.UsuarioId, "Dono Teste", Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        Assert.True(r.Ok);
        var ficha = await servico.FichaAsync(banco.TenantId, clienteId, Ct);
        Assert.NotNull(ficha);
        Assert.Equal(ouro.Id, ficha!.Degrau?.Id);
        Assert.True(ficha.DegrauManual);
        Assert.True(banco.UltimoLog.Gravou("niveis.cliente.degrau_fixado"));
    }

    [Fact]
    public async Task Fixar_degrau_sem_motivo_e_recusado()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        var clienteId = banco.CriarCliente(db);
        var servico = banco.Servico(db);
        var ouro = (await servico.EscadaAsync(banco.TenantId, rastrear: false, Ct)).Single(t => t.Order == 3);

        var r = await servico.FixarDegrauAsync(
            banco.TenantId, clienteId, ouro.Id, "   ", null, banco.UsuarioId, "Dono", Ct);

        Assert.False(r.Ok);
        Assert.Equal(CodigosDeNiveis.MotivoObrigatorio, r.Codigo);
    }

    [Fact]
    public async Task Soltar_degrau_devolve_o_cliente_ao_calculo()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        var (clienteId, _) = banco.ClienteDePrata(db);
        var servico = banco.Servico(db);
        await servico.RecalcularAsync(banco.TenantId, Agora, Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        var escada = await servico.EscadaAsync(banco.TenantId, rastrear: false, Ct);
        var ouro = escada.Single(t => t.Order == 3);
        var prata = escada.Single(t => t.Order == 2);

        await servico.FixarDegrauAsync(banco.TenantId, clienteId, ouro.Id, "Teste", null, banco.UsuarioId, "Dono", Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        await servico.SoltarDegrauAsync(banco.TenantId, clienteId, banco.UsuarioId, "Dono", Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        var ficha = await servico.FichaAsync(banco.TenantId, clienteId, Ct);
        Assert.False(ficha!.DegrauManual);
        Assert.Equal(prata.Id, ficha.Degrau?.Id);
    }

    // ───────────────────────── Cliente+ (NIVEIS §2) ─────────────────────────

    [Fact]
    public async Task Marcar_Cliente_mais_exige_a_marca_ligada_e_um_motivo()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        var clienteId = banco.CriarCliente(db);
        var servico = banco.Servico(db);

        var desligada = await servico.MarcarVipAsync(
            banco.TenantId, clienteId, marcar: true, "Amigo do dono", null, banco.UsuarioId, "Dono", Ct);
        Assert.False(desligada.Ok);
        Assert.Equal(CodigosDeNiveis.NiveisDesligado, desligada.Codigo);
        Assert.Equal(409, desligada.Status);

        await banco.LigarVipAsync(db);

        var semMotivo = await servico.MarcarVipAsync(
            banco.TenantId, clienteId, marcar: true, " ", null, banco.UsuarioId, "Dono", Ct);
        Assert.False(semMotivo.Ok);
        Assert.Equal(CodigosDeNiveis.MotivoObrigatorio, semMotivo.Codigo);
    }

    [Fact]
    public async Task Marca_posta_na_mao_nenhum_worker_tira()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        // Automático ligado com condição que este cliente NÃO cumpre.
        await banco.LigarVipAsync(db, automatico: true, carenciaDias: 0,
            regra: NiveisClienteSeedDefaults.Condicao(CamposDeMetrica.Servicos12m, ">=", 50));

        var clienteId = banco.CriarCliente(db, "Amigo do dono");
        banco.CriarVeiculo(db, clienteId);

        var servico = banco.Servico(db);
        await servico.MarcarVipAsync(banco.TenantId, clienteId, marcar: true,
            "Frota do compadre", null, banco.UsuarioId, "Dono", Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        // Dois recálculos, carência zero: se o worker fosse tirar, tiraria aqui.
        await servico.RecalcularAsync(banco.TenantId, Agora, Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);
        await servico.RecalcularAsync(banco.TenantId, Agora.AddDays(400), Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        var estado = Estado(db, clienteId);
        Assert.True(estado.IsVip);
        Assert.True(estado.VipManual);
    }

    [Fact]
    public async Task Desmarcar_na_mao_fica_desmarcado_mesmo_que_a_regra_bata()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        // Condição que o cliente CUMPRE: sem a decisão humana gravada, o worker remarcaria.
        await banco.LigarVipAsync(db, automatico: true,
            regra: NiveisClienteSeedDefaults.Condicao(CamposDeMetrica.Servicos12m, ">=", 3));

        var (clienteId, _) = banco.ClienteDePrata(db);

        var servico = banco.Servico(db);
        await servico.RecalcularAsync(banco.TenantId, Agora, Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);
        Assert.True(Estado(db, clienteId).IsVip);

        await servico.MarcarVipAsync(banco.TenantId, clienteId, marcar: false,
            "Pediu para não receber tratamento diferente", null, banco.UsuarioId, "Dono", Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        await servico.RecalcularAsync(banco.TenantId, Agora.AddDays(1), Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        var estado = Estado(db, clienteId);
        Assert.False(estado.IsVip);
        // A DECISÃO é o que está gravado, não só a marca — é isto que impede o worker de remarcar.
        Assert.False(estado.VipManual);
    }

    [Fact]
    public async Task Decisao_manual_vencida_devolve_o_cliente_ao_automatico()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        await banco.LigarVipAsync(db, automatico: true, carenciaDias: 0,
            regra: NiveisClienteSeedDefaults.Condicao(CamposDeMetrica.Servicos12m, ">=", 50));

        var clienteId = banco.CriarCliente(db);
        banco.CriarVeiculo(db, clienteId);

        var servico = banco.Servico(db);
        await servico.MarcarVipAsync(banco.TenantId, clienteId, marcar: true,
            "Parceria de três meses", Agora.AddDays(30), banco.UsuarioId, "Dono", Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);
        Assert.True(Estado(db, clienteId).IsVip);

        // Depois da validade: a decisão humana cai e o automático manda (e o automático não bate).
        var uow = new UowDeNiveis(db);
        await servico.RecalcularAsync(banco.TenantId, Agora.AddDays(31), Ct);
        await uow.CommitAsync(Ct);
        await servico.RecalcularAsync(banco.TenantId, Agora.AddDays(32), Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        var estado = Estado(db, clienteId);
        Assert.False(estado.IsVip);
        Assert.Null(estado.VipManual);
    }

    [Fact]
    public async Task Automatico_marca_e_a_perda_respeita_a_carencia_sem_avisar_o_cliente()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        await banco.LigarVipAsync(db, automatico: true, carenciaDias: 60,
            regra: NiveisClienteSeedDefaults.Condicao(CamposDeMetrica.Servicos12m, ">=", 3));

        var clienteId = banco.CriarCliente(db);
        var veiculoId = banco.CriarVeiculo(db, clienteId);
        for (var i = 0; i < 3; i++) banco.CriarOsEntregue(db, clienteId, veiculoId, mesesAtras: 10, total: 400m);

        var servico = banco.Servico(db);
        var uowGanha = new UowDeNiveis(db);
        await servico.RecalcularAsync(banco.TenantId, Agora, Ct);
        await uowGanha.CommitAsync(Ct);

        Assert.True(Estado(db, clienteId).IsVip);
        // AnnounceToCustomer está desligado: o evento sai sem cliente.
        Assert.Null(Assert.Single(uowGanha.De(NiveisClienteEventKeys.VipGranted)).CustomerId);

        // As ordens saem da janela: começa a carência, sem perder a marca.
        var fora = Agora.AddMonths(3);
        await servico.RecalcularAsync(banco.TenantId, fora, Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);
        Assert.True(Estado(db, clienteId).IsVip);

        var uowPerde = new UowDeNiveis(db);
        await servico.RecalcularAsync(banco.TenantId, fora.AddDays(61), Ct);
        await uowPerde.CommitAsync(Ct);

        Assert.False(Estado(db, clienteId).IsVip);
        // Perder a marca é SÓ interno (NIVEIS §2.6): nunca sai com cliente.
        Assert.Null(Assert.Single(uowPerde.De(NiveisClienteEventKeys.VipRemoved)).CustomerId);
    }

    [Fact]
    public async Task As_duas_marcas_convivem_no_mesmo_cliente()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);
        await banco.LigarVipAsync(db);

        var (clienteId, _) = banco.ClienteDePrata(db);

        var servico = banco.Servico(db);
        await servico.RecalcularAsync(banco.TenantId, Agora, Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        await servico.MarcarVipAsync(banco.TenantId, clienteId, marcar: true, "Indicou meia oficina",
            null, banco.UsuarioId, "Dono", Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        var selo = await banco.Leitor(db).SeloAsync(banco.TenantId, clienteId, Ct);

        Assert.NotNull(selo);
        // Degrau E marca, lado a lado — a decisão 8 de NIVEIS em uma linha.
        Assert.Equal(NiveisClienteSeedDefaults.NomePrata, selo!.Degrau?.Nome);
        Assert.True(selo.Vip);
        Assert.Equal(CustomerVipSettings.NomePadrao, selo.VipNome);
    }

    // ───────────────────────── Benefícios: o melhor dos dois (NIVEIS §2.4) ─────────────────────────

    [Fact]
    public void Beneficio_de_duas_fontes_e_o_melhor_de_cada_um_nunca_a_soma()
    {
        var degrau = new BeneficiosDeNivel
        {
            DescontoPercentual = 15m,
            GarantiaDias = 30,
            GarantiaKm = 1_000,
            PrioridadeAgenda = 1,
            Cortesias = ["Café", "Leva-e-traz"],
        };
        var vip = new BeneficiosDeNivel
        {
            DescontoPercentual = 10m,
            GarantiaDias = 15,
            GarantiaKm = 5_000,
            PrioridadeAgenda = 3,
            Cortesias = ["Leva-e-traz", "Lavagem"],
        };

        var r = BeneficiosDeNivel.Resolver(degrau, vip);

        // Somar daria 25% a quem é Ouro e Cliente+ sem ninguém ter decidido isso.
        Assert.Equal(15m, r.DescontoPercentual);
        Assert.Equal(3, r.PrioridadeAgenda);
        // Dias e km cada um por si: podem vir de fontes DIFERENTES, e vêm.
        Assert.Equal(30, r.GarantiaDias);
        Assert.Equal(5_000, r.GarantiaKm);
        // Cortesias: união sem repetir.
        Assert.Equal(["Café", "Leva-e-traz", "Lavagem"], r.Cortesias);

        Assert.Equal(FonteDeBeneficio.Degrau, r.Linhas.Single(l => l.Chave == "descontoPercentual").Fonte);
        Assert.Equal(FonteDeBeneficio.Vip, r.Linhas.Single(l => l.Chave == "prioridadeAgenda").Fonte);
        Assert.Equal(FonteDeBeneficio.Degrau, r.Linhas.Single(l => l.Chave == "garantiaDias").Fonte);
        Assert.Equal(FonteDeBeneficio.Vip, r.Linhas.Single(l => l.Chave == "garantiaKm").Fonte);
    }

    [Fact]
    public void Beneficio_ausente_nao_entra_na_lista_e_nao_vale_zero_de_ninguem()
    {
        var r = BeneficiosDeNivel.Resolver(new BeneficiosDeNivel { DescontoPercentual = 5m }, null);

        Assert.Equal(5m, r.DescontoPercentual);
        Assert.Equal(0, r.GarantiaDias);
        Assert.Single(r.Linhas);
        Assert.Equal("descontoPercentual", r.Linhas[0].Chave);
    }

    [Fact]
    public void Beneficio_fora_de_faixa_e_normalizado_antes_de_gravar()
    {
        var b = new BeneficiosDeNivel
        {
            DescontoPercentual = 180m,
            GarantiaDias = -5,
            Cortesias = ["  Café  ", "café", "", "Lavagem"],
        }.Normalizar();

        Assert.Equal(100m, b.DescontoPercentual);
        Assert.Equal(0, b.GarantiaDias);
        Assert.Equal(["Café", "Lavagem"], b.Cortesias);
    }

    [Fact]
    public async Task Beneficio_efetivo_sai_resolvido_pela_porta()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);
        var vip = await banco.LigarVipAsync(db);

        var servico = banco.Servico(db);
        var escada = await servico.EscadaAsync(banco.TenantId, rastrear: true, Ct);
        escada.Single(t => t.Order == 2).BenefitsJson =
            BeneficiosDeNivel.Gravar(new BeneficiosDeNivel { DescontoPercentual = 5m, GarantiaDias = 10 });
        vip.BenefitsJson =
            BeneficiosDeNivel.Gravar(new BeneficiosDeNivel { DescontoPercentual = 12m, GarantiaDias = 5 });
        await db.SaveChangesAsync(Ct);

        var (clienteId, _) = banco.ClienteDePrata(db);
        await servico.RecalcularAsync(banco.TenantId, Agora, Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);
        await servico.MarcarVipAsync(banco.TenantId, clienteId, marcar: true, "Parceiro", null, banco.UsuarioId, "Dono", Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        var b = await banco.Leitor(db).BeneficiosAsync(banco.TenantId, clienteId, Ct);

        Assert.Equal(12m, b.DescontoPercentual);
        Assert.Equal(10, b.GarantiaDias);
        Assert.Equal(FonteDeBeneficio.Vip, b.Linhas.Single(l => l.Chave == "descontoPercentual").Fonte);
        Assert.Equal(FonteDeBeneficio.Degrau, b.Linhas.Single(l => l.Chave == "garantiaDias").Fonte);
    }

    // ───────────────────────── A porta ITierReader (NIVEIS §4) ─────────────────────────

    [Fact]
    public async Task Porta_devolve_selo_em_lote_numa_consulta()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        var (prataId, _) = banco.ClienteDePrata(db, "Prata");
        var baseId = banco.CriarCliente(db, "Base");
        banco.CriarVeiculo(db, baseId);

        await banco.Servico(db).RecalcularAsync(banco.TenantId, Agora, Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        var selos = await banco.Leitor(db).SelosAsync(banco.TenantId, [prataId, baseId, Guid.CreateVersion7()], Ct);

        Assert.Equal(NiveisClienteSeedDefaults.NomePrata, selos[prataId].Degrau?.Nome);
        Assert.Equal(NiveisClienteSeedDefaults.NomeBase, selos[baseId].Degrau?.Nome);
        // Cliente desconhecido simplesmente não aparece: ausência é "sem selo", nunca erro.
        Assert.Equal(2, selos.Count);
    }

    [Fact]
    public async Task Porta_com_o_modulo_desligado_nao_devolve_selo_nem_beneficio()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        var (clienteId, _) = banco.ClienteDePrata(db);
        await banco.Servico(db).RecalcularAsync(banco.TenantId, Agora, Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        // O dono desliga o módulo: o selo tem de desaparecer de todas as telas na hora.
        var settings = db.TenantSettings.IgnoreQueryFilters().First(s => s.TenantId == banco.TenantId);
        settings.TiersEnabled = false;
        await db.SaveChangesAsync(Ct);

        using var outroEscopo = banco.Novo();
        var leitor = banco.Leitor(outroEscopo);

        Assert.False(await leitor.LigadoAsync(banco.TenantId, Ct));
        Assert.Null(await leitor.SeloAsync(banco.TenantId, clienteId, Ct));
        Assert.Equal(BeneficiosEfetivos.Nenhum, await leitor.BeneficiosAsync(banco.TenantId, clienteId, Ct));
    }

    [Fact]
    public async Task Porta_neutra_responde_sem_selo_e_sem_beneficio_em_vez_de_quebrar()
    {
        var neutra = new TierReaderNeutro();
        var tenantId = Guid.CreateVersion7();
        var clienteId = Guid.CreateVersion7();

        Assert.False(await neutra.LigadoAsync(tenantId, Ct));
        Assert.Null(await neutra.SeloAsync(tenantId, clienteId, Ct));
        Assert.Empty(await neutra.SelosAsync(tenantId, [clienteId], Ct));
        Assert.Equal(BeneficiosEfetivos.Nenhum, await neutra.BeneficiosAsync(tenantId, clienteId, Ct));
    }

    // ───────────────────────── Régua (API §25.1) ─────────────────────────

    [Fact]
    public async Task Escada_sem_o_degrau_de_ordem_1_e_recusada()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        var servico = banco.Servico(db);
        var escada = await servico.EscadaAsync(banco.TenantId, rastrear: false, Ct);

        var r = await servico.SalvarEscadaAsync(banco.TenantId, new EdicaoDaEscada(
            escada.Where(t => !t.EhBase).Select(t => new DegrauEditado(t.Id, t.Name, t.Order)).ToList()), Ct);

        Assert.False(r.Ok);
        Assert.Equal(CodigosDeNiveis.DegrauBaseObrigatorio, r.Codigo);
    }

    [Fact]
    public async Task Regra_com_campo_que_a_oficina_nao_mede_e_recusada_como_regra_invalida()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        // Financeiro DESLIGADO: `inadimplente` não é métrica desta oficina.
        banco.LigarNiveis(db, financeiro: false);

        var servico = banco.Servico(db);
        var escada = await servico.EscadaAsync(banco.TenantId, rastrear: false, Ct);

        var r = await servico.SalvarEscadaAsync(banco.TenantId, new EdicaoDaEscada(
        [
            new DegrauEditado(escada.Single(t => t.EhBase).Id, "Cliente", 1),
            new DegrauEditado(null, "Bom pagador", 2,
                Regras: NiveisClienteSeedDefaults.Condicao(CamposDeMetrica.Inadimplente, "=", false)),
        ]), Ct);

        Assert.False(r.Ok);
        // Campo escrito errado viraria condição eternamente falsa e ninguém descobriria o motivo.
        Assert.Equal(CodigosDeNiveis.RegraInvalida, r.Codigo);
        Assert.Contains("degraus[1].regras", r.Campos.Keys);
    }

    [Fact]
    public async Task Duas_ordens_iguais_na_escada_sao_recusadas()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        var servico = banco.Servico(db);

        var r = await servico.SalvarEscadaAsync(banco.TenantId, new EdicaoDaEscada(
        [
            new DegrauEditado(null, "Cliente", 1),
            new DegrauEditado(null, "Prata", 2),
            new DegrauEditado(null, "Ouro", 2),
        ]), Ct);

        Assert.False(r.Ok);
        Assert.Contains("degraus", r.Campos.Keys);
    }

    [Fact]
    public async Task Degrau_com_cliente_fixado_na_mao_nao_pode_ser_apagado()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        var clienteId = banco.CriarCliente(db);
        var servico = banco.Servico(db);
        var escada = await servico.EscadaAsync(banco.TenantId, rastrear: false, Ct);
        var ouro = escada.Single(t => t.Order == 3);

        await servico.FixarDegrauAsync(banco.TenantId, clienteId, ouro.Id, "Teste", null, banco.UsuarioId, "Dono", Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        var r = await servico.SalvarEscadaAsync(banco.TenantId, new EdicaoDaEscada(
            escada.Where(t => t.Id != ouro.Id).Select(t => new DegrauEditado(t.Id, t.Name, t.Order)).ToList()), Ct);

        Assert.False(r.Ok);
        Assert.Equal(CodigosDeNiveis.DegrauEmUso, r.Codigo);
        Assert.Equal(409, r.Status);
    }

    [Fact]
    public async Task Automatico_do_vip_nao_liga_sem_condicao_escrita()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        var servico = banco.Servico(db);

        // Interruptor morto: regra vazia não bate, então ninguém seria marcado e o dono acharia que
        // o sistema está quebrado.
        var r = await servico.SalvarVipAsync(banco.TenantId, new EdicaoDoVip(Ligado: true, AutomaticoLigado: true), Ct);

        Assert.False(r.Ok);
        Assert.Contains("regras", r.Campos.Keys);

        var vip = await servico.VipAsync(banco.TenantId, rastrear: false, Ct);
        Assert.False(vip.AutomaticEnabled);
        Assert.False(vip.Enabled);
    }

    [Fact]
    public async Task Salvar_a_regua_grava_auditoria()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        var servico = banco.Servico(db);
        var escada = await servico.EscadaAsync(banco.TenantId, rastrear: false, Ct);

        var r = await servico.SalvarEscadaAsync(banco.TenantId, new EdicaoDaEscada(
            escada.Select(t => new DegrauEditado(
                t.Id,
                t.EhBase ? "Cliente da casa" : t.Name,
                t.Order,
                Regras: t.EhBase ? null : RegrasDeNivel.Ler(t.RulesJson))).ToList()), Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        Assert.True(r.Ok, r.Erro);
        Assert.True(banco.UltimoLog.Gravou("niveis.cliente.escada_salva"));
        Assert.Equal("Cliente da casa",
            db.CustomerTiers.IgnoreQueryFilters().Single(t => t.Order == 1).Name);
    }

    [Fact]
    public async Task Modulo_desligado_recusa_as_escritas_com_409()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();

        var servico = banco.Servico(db);
        var clienteId = banco.CriarCliente(db);

        foreach (var r in new[]
                 {
                     await servico.SalvarEscadaAsync(banco.TenantId, new EdicaoDaEscada([new DegrauEditado(null, "X", 1)]), Ct),
                     await servico.SalvarVipAsync(banco.TenantId, new EdicaoDoVip(Ligado: true), Ct),
                     await servico.FixarDegrauAsync(banco.TenantId, clienteId, Guid.CreateVersion7(), "x", null, null, null, Ct),
                     await servico.SoltarDegrauAsync(banco.TenantId, clienteId, null, null, Ct),
                     await servico.MarcarVipAsync(banco.TenantId, clienteId, true, "x", null, null, null, Ct),
                 })
        {
            Assert.False(r.Ok);
            Assert.Equal(CodigosDeNiveis.NiveisDesligado, r.Codigo);
            Assert.Equal(409, r.Status);
        }
    }

    // ───────────────────────── Simulação (NIVEIS decisão 7) ─────────────────────────

    [Fact]
    public async Task Simulacao_mostra_quem_cai_onde_e_nao_salva_nada()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        var (prataId, _) = banco.ClienteDePrata(db, "Prata");
        banco.CriarVeiculo(db, banco.CriarCliente(db, "Novo"));

        var servico = banco.Servico(db);
        await servico.RecalcularAsync(banco.TenantId, Agora, Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        var escada = await servico.EscadaAsync(banco.TenantId, rastrear: false, Ct);

        // Régua PROPOSTA: Prata passa a exigir 10 serviços, então o cliente de Prata cairia.
        var proposta = new EdicaoDaEscada(escada.Select(t => new DegrauEditado(
            t.Id, t.Name, t.Order,
            Regras: t.Order == 2
                ? NiveisClienteSeedDefaults.Condicao(CamposDeMetrica.Servicos12m, ">=", 10)
                : t.EhBase ? null : RegrasDeNivel.Ler(t.RulesJson))).ToList());

        var s = await servico.SimularAsync(banco.TenantId, proposta, null, Ct);

        var baseSimulada = s.Degraus.Single(d => d.Ordem == 1);
        Assert.Equal(2, baseSimulada.Clientes);
        Assert.Contains(baseSimulada.De, o => o.Degrau == NiveisClienteSeedDefaults.NomePrata && o.Quantos == 1);
        Assert.Equal(0, s.Degraus.Single(d => d.Ordem == 2).Clientes);

        // Nada gravado: o degrau salvo do cliente continua Prata.
        var prata = escada.Single(t => t.Order == 2);
        Assert.Equal(prata.Id, Estado(db, prataId).TierId);
        Assert.Equal(
            NiveisClienteSeedDefaults.NomePrata,
            db.CustomerTiers.IgnoreQueryFilters().Single(t => t.Id == prata.Id).Name);
    }

    [Fact]
    public async Task Simulacao_do_vip_respeita_a_decisao_humana()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);
        await banco.LigarVipAsync(db);

        var clienteId = banco.CriarCliente(db, "Amigo do dono");
        banco.CriarVeiculo(db, clienteId);

        var servico = banco.Servico(db);
        await servico.RecalcularAsync(banco.TenantId, Agora, Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);
        await servico.MarcarVipAsync(banco.TenantId, clienteId, marcar: true, "Relação, não conta",
            null, banco.UsuarioId, "Dono", Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        // Proposta de condição automática que este cliente NÃO cumpre: dizer que ele "perde a marca"
        // seria mentira, porque o worker não tira marca posta na mão.
        var s = await servico.SimularAsync(banco.TenantId, null, new EdicaoDoVip(
            AutomaticoLigado: true,
            Regras: NiveisClienteSeedDefaults.Condicao(CamposDeMetrica.Servicos12m, ">=", 50)), Ct);

        Assert.Equal(1, s.Vip.Quantos);
        Assert.Equal(0, s.Vip.Perdem);
    }

    // ───────────────────────── Ficha (API §25.2) ─────────────────────────

    [Fact]
    public async Task Ficha_mostra_a_conta_aberta_e_o_historico()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        var (clienteId, veiculoId) = banco.ClienteDePrata(db);
        banco.CriarPlano(db, veiculoId, PlanStatus.Ok);

        var servico = banco.Servico(db);
        await servico.RecalcularAsync(banco.TenantId, Agora, Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        var ficha = await servico.FichaAsync(banco.TenantId, clienteId, Ct);

        Assert.NotNull(ficha);
        Assert.Equal(NiveisClienteSeedDefaults.NomePrata, ficha!.Degrau?.Name);
        Assert.Equal(3, ficha.Metricas.Servicos12m);
        Assert.Equal(1_200m, ficha.Metricas.ValorGasto12m);
        Assert.Equal(100, ficha.Metricas.AderenciaPreventiva);
        Assert.NotNull(ficha.CalculadoEm);
        var linha = Assert.Single(ficha.Historico);
        Assert.Equal(CustomerTierHistory.TipoDegrau, linha.Tipo);
        Assert.True(linha.Automatico);
    }

    [Fact]
    public async Task Ficha_de_cliente_nunca_calculado_nao_vem_vazia_e_nao_grava()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        var (clienteId, _) = banco.ClienteDePrata(db);

        var ficha = await banco.Servico(db).FichaAsync(banco.TenantId, clienteId, Ct);

        Assert.NotNull(ficha);
        Assert.Equal(NiveisClienteSeedDefaults.NomePrata, ficha!.Degrau?.Name);
        Assert.Null(ficha.CalculadoEm);
        // GET não escreve: nenhum estado foi criado.
        Assert.Empty(db.CustomerTierStates.IgnoreQueryFilters().Where(e => e.CustomerId == clienteId));
    }

    [Fact]
    public async Task Ficha_de_cliente_inexistente_e_nula()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        Assert.Null(await banco.Servico(db).FichaAsync(banco.TenantId, Guid.CreateVersion7(), Ct));
    }

    // ───────────────────────── Job das 02:00 ─────────────────────────

    [Fact]
    public async Task Job_so_roda_na_janela_das_duas_da_manha_e_uma_vez_por_dia()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);
        banco.ClienteDePrata(db);

        var servico = banco.Servico(db);
        var uow = new UowDeNiveis(db);
        var job = new NiveisClienteJob(servico, uow, NullLogger<NiveisClienteJob>.Instance);

        // 14:00 local: fora da janela, não roda (o recálculo é de madrugada, junto do preventivo).
        await job.RunAsync(banco.TenantId, new DateTime(2026, 12, 7, 14, 0, 0, DateTimeKind.Unspecified), Ct);
        Assert.Empty(db.CustomerTierStates.IgnoreQueryFilters());

        // 02:10 local: roda.
        await job.RunAsync(banco.TenantId, new DateTime(2026, 12, 7, 2, 10, 0, DateTimeKind.Unspecified), Ct);
        var quantos = db.CustomerTierStates.IgnoreQueryFilters().Count();
        Assert.True(quantos > 0);

        // Mesmo dia, segundo tick: a guarda de data não deixa rodar de novo.
        var antes = db.CustomerTierHistory.IgnoreQueryFilters().Count();
        await job.RunAsync(banco.TenantId, new DateTime(2026, 12, 7, 2, 40, 0, DateTimeKind.Unspecified), Ct);
        Assert.Equal(antes, db.CustomerTierHistory.IgnoreQueryFilters().Count());
    }

    [Fact]
    public async Task Job_nao_roda_com_o_modulo_desligado()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.ClienteDePrata(db);

        var job = new NiveisClienteJob(banco.Servico(db), new UowDeNiveis(db), NullLogger<NiveisClienteJob>.Instance);
        await job.RunAsync(banco.TenantId, new DateTime(2026, 12, 7, 2, 10, 0, DateTimeKind.Unspecified), Ct);

        Assert.Empty(db.CustomerTierStates.IgnoreQueryFilters());
        Assert.Equal("niveis.cliente", job.Key);
    }

    // ───────────────────────── Contrato de fio (API §25.1) ─────────────────────────

    /// <summary>
    /// Opções do <c>System.Text.Json</c> que o Minimal API usa — é o que decide se o corpo que o
    /// front manda chega inteiro no endpoint.
    /// </summary>
    private static readonly System.Text.Json.JsonSerializerOptions Web =
        new(System.Text.Json.JsonSerializerDefaults.Web);

    [Fact]
    public void Corpo_do_put_de_degraus_chega_com_a_regra_e_os_beneficios_inteiros()
    {
        // O corpo exatamente como a tela de Configurações › Níveis o monta. Teste com dublê não pega
        // montagem de requisição, então o que dá para travar aqui é a desserialização do contrato.
        const string corpo = """
        {
          "degraus": [
            { "id": null, "nome": "Cliente", "ordem": 1 },
            {
              "nome": "Cliente Prata",
              "ordem": 2,
              "cor": "#94a3b8",
              "carenciaDias": 45,
              "ativo": true,
              "regras": {
                "modo": "e",
                "condicoes": [
                  { "modo": "ou", "condicoes": [
                    { "campo": "servicos12m", "op": ">=", "valor": 3 },
                    { "campo": "valorGasto12m", "op": ">=", "valor": 2000 }
                  ]},
                  { "campo": "veiculosAtivos", "op": ">=", "valor": 1 }
                ]
              },
              "beneficios": {
                "descontoPercentual": 7.5,
                "garantiaDias": 30,
                "cortesias": ["Café", "Leva-e-traz"],
                "avisarSubida": true
              }
            }
          ]
        }
        """;

        var req = System.Text.Json.JsonSerializer
            .Deserialize<MareAuto.API.Endpoints.Niveis.EscadaRequest>(corpo, Web);

        Assert.NotNull(req);
        var prata = req!.Degraus![1];
        Assert.Equal("Cliente Prata", prata.Nome);
        Assert.Equal(45, prata.CarenciaDias);
        Assert.Equal(7.5m, prata.Beneficios!.DescontoPercentual);
        Assert.Equal(["Café", "Leva-e-traz"], prata.Beneficios.Cortesias);
        Assert.True(prata.Beneficios.AvisarSubida);

        // A regra tem de chegar AVALIÁVEL: se o `valor` virasse JsonElement, toda comparação cairia
        // no ramo de texto e a condição nunca bateria.
        var campos = CalculadoraDeMetricas.CamposValidos(financeiro: false, pesquisa: true);
        Assert.True(RegrasDeNivel.Conferir(prata.Regras, campos).Ok);
        Assert.True(RegrasDeNivel.Bate(prata.Regras, new Dictionary<string, object?>
        {
            [CamposDeMetrica.Servicos12m] = 3,
            [CamposDeMetrica.ValorGasto12m] = 0m,
            [CamposDeMetrica.VeiculosAtivos] = 1,
        }));
    }

    [Fact]
    public void Resposta_sai_em_camelCase_com_as_chaves_que_o_front_consome()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(
            new MareAuto.API.Endpoints.Niveis.VipDaConfig(
                Ligado: true,
                Nome: "Cliente+",
                Cor: "#7c3aed",
                AutomaticoLigado: false,
                Regras: NiveisClienteSeedDefaults.Condicao(CamposDeMetrica.Servicos12m, ">=", 6),
                Beneficios: new BeneficiosDeNivel { DescontoPercentual = 10m, Cortesias = ["Lavagem"] },
                CarenciaDias: 60,
                AvisarCliente: false,
                Clientes: 4),
            Web);

        foreach (var chave in new[]
                 {
                     "\"ligado\"", "\"automaticoLigado\"", "\"carenciaDias\"", "\"avisarCliente\"",
                     "\"regras\"", "\"campo\"", "\"op\"", "\"valor\"",
                     "\"beneficios\"", "\"descontoPercentual\"", "\"cortesias\"",
                 })
            Assert.Contains(chave, json);

        // `ehGrupo` é derivado e está marcado com JsonIgnore: se vazar, a tela passa a mandá-lo de
        // volta no PUT e o editor de regra ganha um campo que não existe.
        Assert.DoesNotContain("ehGrupo", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Beneficio_efetivo_serializa_o_valor_com_o_tipo_certo()
    {
        var r = BeneficiosDeNivel.Resolver(
            new BeneficiosDeNivel { DescontoPercentual = 12.5m, Cortesias = ["Lavagem"] },
            new BeneficiosDeNivel { PrioridadeAgenda = 2 });

        var json = System.Text.Json.JsonSerializer.Serialize(
            r.Linhas.Select(l => new MareAuto.API.Endpoints.Niveis.BeneficioDoCliente(
                l.Chave, l.Rotulo, l.Valor, l.Fonte)).ToList(),
            Web);

        // Número sai número e lista sai lista: `object?` serializado como string faria a tela
        // formatar "12.5" como texto e perder a casa decimal do pt-BR.
        Assert.Contains("\"valor\":12.5", json);
        Assert.Contains("\"valor\":[\"Lavagem\"]", json);
        Assert.Contains($"\"fonte\":\"{FonteDeBeneficio.Vip}\"", json);
    }

    // ───────────────────────── Apoio ─────────────────────────

    private static CustomerTierState Estado(Microsoft.EntityFrameworkCore.DbContext db, Guid clienteId) =>
        ((MareAuto.Infrastructure.Data.AppDbContext)db).CustomerTierStates
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Single(e => e.CustomerId == clienteId);
}
