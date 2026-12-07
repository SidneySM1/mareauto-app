using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Services.Warranties;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Garantia;

/// <summary>
/// Regras do <c>WarrantyService</c> (GAR-01/GAR-02; RN-27/RN-28). O que está travado aqui:
/// a herança de prazo/km (item → tenant), a idempotência por item, o que a reentrega NÃO desfaz,
/// o acionamento com o evento certo, a expiração por data e por km, e a edição/anulação.
/// </summary>
public class WarrantyServiceTests
{
    // ═════════════════════════ Geração em T26 (RN-27) ═════════════════════════

    [Fact]
    public async Task Gera_uma_garantia_por_item_com_prazo_e_km_do_item()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var entrega = new DateTime(2026, 12, 1, 15, 0, 0, DateTimeKind.Utc);
        var os = banco.OsEntregue(db, 1001, entrega, kmSaida: 150_000);
        await db.SaveChangesAsync();

        s.Porta.Itens[os.Id] =
        [
            GarantiaBanco.Item("Pastilhas de freio dianteiras", dias: 90, km: 10_000),
            GarantiaBanco.Item("Correia dentada", dias: 365, km: 50_000, tipo: "Part"),
        ];

        var geradas = await s.Garantias.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Teste", default);
        await s.Uow.CommitAsync(default);

        Assert.Equal(2, geradas.Count);

        var pastilhas = await db.ServiceWarranties.FirstAsync(g => g.Description.StartsWith("Pastilhas"));
        Assert.Equal(WarrantyStatus.Active, pastilhas.Status);
        Assert.Equal(new DateOnly(2026, 12, 1), pastilhas.StartsAt);
        Assert.Equal(new DateOnly(2026, 12, 1).AddDays(90), pastilhas.EndsAt);
        Assert.Equal(150_000, pastilhas.StartKm);
        Assert.Equal(160_000, pastilhas.EndKm);
        Assert.Equal(banco.VeiculoId, pastilhas.VehicleId);
        Assert.Equal(banco.ClienteId, pastilhas.CustomerId);

        var correia = await db.ServiceWarranties.FirstAsync(g => g.Description == "Correia dentada");
        Assert.Equal(new DateOnly(2026, 12, 1).AddDays(365), correia.EndsAt);
        Assert.Equal(200_000, correia.EndKm);
    }

    [Fact]
    public async Task Item_sem_prazo_herda_o_padrao_do_tenant()
    {
        using var banco = new GarantiaBanco(cfg =>
        {
            cfg.DefaultWarrantyDays = 60;
            cfg.DefaultWarrantyKm = 3_000;
        });
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var entrega = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var os = banco.OsEntregue(db, 1002, entrega, kmSaida: 100_000);
        await db.SaveChangesAsync();

        s.Porta.Itens[os.Id] = [GarantiaBanco.Item("Troca de óleo e filtro")];

        await s.Garantias.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Teste", default);
        await s.Uow.CommitAsync(default);

        var g = await db.ServiceWarranties.SingleAsync();
        Assert.Equal(new DateOnly(2026, 12, 1).AddDays(60), g.EndsAt);
        Assert.Equal(103_000, g.EndKm);
    }

    [Fact]
    public async Task Item_com_zero_em_dias_e_km_nao_gera_garantia()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = banco.OsEntregue(db, 1003, DateTime.UtcNow);
        await db.SaveChangesAsync();

        // Peça trazida pelo cliente: a oficina não garante nada.
        s.Porta.Itens[os.Id] = [GarantiaBanco.Item("Pastilha do cliente", dias: 0, km: 0)];

        var geradas = await s.Garantias.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Teste", default);
        await s.Uow.CommitAsync(default);

        Assert.Empty(geradas);
        Assert.Equal(0, await db.ServiceWarranties.CountAsync());
    }

    [Fact]
    public async Task Garantia_so_por_km_fica_sem_prazo_e_vice_versa()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = banco.OsEntregue(db, 1004, DateTime.UtcNow, kmSaida: 50_000);
        await db.SaveChangesAsync();

        s.Porta.Itens[os.Id] =
        [
            GarantiaBanco.Item("Bateria 60Ah", dias: 365, km: 0),
            GarantiaBanco.Item("Alinhamento", dias: 0, km: 2_000),
        ];

        await s.Garantias.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Teste", default);
        await s.Uow.CommitAsync(default);

        var bateria = await db.ServiceWarranties.FirstAsync(g => g.Description.StartsWith("Bateria"));
        Assert.NotNull(bateria.EndsAt);
        Assert.Null(bateria.EndKm);

        var alinhamento = await db.ServiceWarranties.FirstAsync(g => g.Description == "Alinhamento");
        Assert.Null(alinhamento.EndsAt);
        Assert.Equal(52_000, alinhamento.EndKm);
    }

    [Fact]
    public async Task Rodar_de_novo_atualiza_em_vez_de_duplicar()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = banco.OsEntregue(db, 1005, new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc), kmSaida: 90_000);
        await db.SaveChangesAsync();

        var item = GarantiaBanco.Item("Pastilhas", dias: 90, km: 10_000);
        s.Porta.Itens[os.Id] = [item];

        await s.Garantias.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Teste", default);
        await s.Uow.CommitAsync(default);

        // Reentrega (T28 → T26 de novo) com km maior: a MESMA garantia é recalculada.
        os.MileageOut = 95_000;
        os.DeliveredAt = new DateTime(2026, 11, 10, 0, 0, 0, DateTimeKind.Utc);
        await s.Garantias.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Teste", default);
        await s.Uow.CommitAsync(default);

        var g = await db.ServiceWarranties.SingleAsync();
        Assert.Equal(item.QuoteItemId, g.QuoteItemId);
        Assert.Equal(new DateOnly(2026, 11, 10), g.StartsAt);
        Assert.Equal(95_000, g.StartKm);
        Assert.Equal(105_000, g.EndKm);
    }

    [Fact]
    public async Task Reentrega_nao_ressuscita_garantia_anulada_nem_desfaz_acionada()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = banco.OsEntregue(db, 1006, DateTime.UtcNow, kmSaida: 80_000);
        await db.SaveChangesAsync();

        var anulado = GarantiaBanco.Item("Item anulado", dias: 90, km: 10_000);
        var acionado = GarantiaBanco.Item("Item acionado", dias: 90, km: 10_000);
        s.Porta.Itens[os.Id] = [anulado, acionado];

        await s.Garantias.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Teste", default);
        await s.Uow.CommitAsync(default);

        var g1 = await db.ServiceWarranties.FirstAsync(g => g.QuoteItemId == anulado.QuoteItemId);
        g1.Status = WarrantyStatus.Void;
        g1.VoidReason = "Uso indevido";
        var g2 = await db.ServiceWarranties.FirstAsync(g => g.QuoteItemId == acionado.QuoteItemId);
        g2.Status = WarrantyStatus.Claimed;
        await db.SaveChangesAsync();

        await s.Garantias.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Teste", default);
        await s.Uow.CommitAsync(default);

        Assert.Equal(WarrantyStatus.Void, (await db.ServiceWarranties.FirstAsync(g => g.QuoteItemId == anulado.QuoteItemId)).Status);
        Assert.Equal(WarrantyStatus.Claimed, (await db.ServiceWarranties.FirstAsync(g => g.QuoteItemId == acionado.QuoteItemId)).Status);
    }

    [Fact]
    public async Task Nao_gera_antes_da_entrega()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = banco.OsEntregue(db, 1007, DateTime.UtcNow);
        os.Status = ServiceOrderStatus.InProgress;
        os.DeliveredAt = null;
        await db.SaveChangesAsync();

        s.Porta.Itens[os.Id] = [GarantiaBanco.Item("Pastilhas", dias: 90, km: 10_000)];

        var geradas = await s.Garantias.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Teste", default);
        Assert.Empty(geradas);
    }

    [Fact]
    public async Task Sem_o_modulo_orcamento_nao_inventa_garantia()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var porta = new GarantiaBanco.PortaFake { Disponivel = false };
        var s = banco.Montar(db, porta);

        var os = banco.OsEntregue(db, 1008, DateTime.UtcNow);
        await db.SaveChangesAsync();

        var geradas = await s.Garantias.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Teste", default);
        Assert.Empty(geradas);
    }

    [Fact]
    public async Task Gravar_garantia_grava_ActivityLog()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = banco.OsEntregue(db, 1009, DateTime.UtcNow);
        await db.SaveChangesAsync();
        s.Porta.Itens[os.Id] = [GarantiaBanco.Item("Pastilhas", dias: 90, km: 10_000)];

        await s.Garantias.GerarDaEntregaAsync(banco.TenantId, os.Id, null, "Teste", default);
        await s.Uow.CommitAsync(default);

        var log = await db.ActivityLogs.FirstOrDefaultAsync(l => l.Action == "garantia.gerada");
        Assert.NotNull(log);
        Assert.Equal(os.Id, log!.EntityId);
    }

    // ═════════════════════════ Acionamento (RN-28) ═════════════════════════

    [Fact]
    public async Task Acionar_liga_a_garantia_ao_retorno_e_publica_warranty_claimed()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var original = banco.OsEntregue(db, 2001, DateTime.UtcNow.AddDays(-10), kmSaida: 150_000);
        await db.SaveChangesAsync();
        s.Porta.Itens[original.Id] = [GarantiaBanco.Item("Pastilhas", dias: 90, km: 10_000)];
        await s.Garantias.GerarDaEntregaAsync(banco.TenantId, original.Id, null, "Teste", default);
        await s.Uow.CommitAsync(default);

        var retorno = banco.OsDeRetorno(db, 2002, original.Id);
        await db.SaveChangesAsync();

        var (garantias, erro) = await s.Garantias.RegistrarRetornoAsync(
            banco.TenantId, retorno.Id, null, null, "Recepção", default);
        await s.Uow.CommitAsync(default);

        Assert.Null(erro);
        Assert.Single(garantias);

        var g = await db.ServiceWarranties.SingleAsync();
        Assert.Equal(retorno.Id, g.ClaimedInServiceOrderId);
        // RN-28: só vira Claimed quando o RETORNO é entregue — o conserto ainda não aconteceu.
        Assert.Equal(WarrantyStatus.Active, g.Status);
        Assert.True(g.RetornoEmAberto);

        Assert.Contains(GarantiaEventKeys.Claimed, s.Despachante.Chaves);
        var evento = s.Despachante.Eventos.First(e => e.EventKey == GarantiaEventKeys.Claimed);
        Assert.Equal(2002, evento.Variables["os.numero"]);
        Assert.Equal(2001, evento.Variables["resumo.osOriginal"]);
        Assert.Equal("Civic", evento.Variables["veiculo.modelo"]);
        // O mecânico da OS original entra como destinatário extra (NOTIFICACOES §3).
        Assert.Equal(banco.MecanicoId, evento.Variables[DomainEventKeys.DestinatariosUsuarios]);
    }

    [Fact]
    public async Task Acionar_e_idempotente_e_nao_republica_o_aviso()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var original = banco.OsEntregue(db, 2003, DateTime.UtcNow.AddDays(-5));
        await db.SaveChangesAsync();
        s.Porta.Itens[original.Id] = [GarantiaBanco.Item("Pastilhas", dias: 90, km: 10_000)];
        await s.Garantias.GerarDaEntregaAsync(banco.TenantId, original.Id, null, "Teste", default);
        await s.Uow.CommitAsync(default);

        var retorno = banco.OsDeRetorno(db, 2004, original.Id);
        await db.SaveChangesAsync();

        await s.Garantias.RegistrarRetornoAsync(banco.TenantId, retorno.Id, null, null, "Recepção", default);
        await s.Uow.CommitAsync(default);
        var (_, erro) = await s.Garantias.RegistrarRetornoAsync(banco.TenantId, retorno.Id, null, null, "Recepção", default);
        await s.Uow.CommitAsync(default);

        Assert.Null(erro);
        Assert.Equal(1, s.Despachante.Chaves.Count(k => k == GarantiaEventKeys.Claimed));
    }

    [Fact]
    public async Task Garantia_com_retorno_em_andamento_nao_e_repontada_para_outro_retorno()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var original = banco.OsEntregue(db, 2101, DateTime.UtcNow.AddDays(-7));
        await db.SaveChangesAsync();
        s.Porta.Itens[original.Id] = [GarantiaBanco.Item("Pastilhas", dias: 90, km: 10_000)];
        await s.Garantias.GerarDaEntregaAsync(banco.TenantId, original.Id, null, "Teste", default);
        await s.Uow.CommitAsync(default);

        var primeiro = banco.OsDeRetorno(db, 2102, original.Id);
        var segundo = banco.OsDeRetorno(db, 2103, original.Id);
        await db.SaveChangesAsync();

        await s.Garantias.RegistrarRetornoAsync(banco.TenantId, primeiro.Id, null, null, "Recepção", default);
        await s.Uow.CommitAsync(default);

        var (_, erro) = await s.Garantias.RegistrarRetornoAsync(banco.TenantId, segundo.Id, null, null, "Recepção", default);

        Assert.Equal(CodigosDeGarantia.OperacaoInvalida, erro!.Code);
        Assert.Equal(primeiro.Id, (await db.ServiceWarranties.SingleAsync()).ClaimedInServiceOrderId);
    }

    [Fact]
    public async Task Acionar_recusa_OS_que_nao_e_retorno()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var comum = banco.OsEntregue(db, 2005, DateTime.UtcNow);
        await db.SaveChangesAsync();

        var (_, erro) = await s.Garantias.RegistrarRetornoAsync(banco.TenantId, comum.Id, null, null, "Recepção", default);

        Assert.NotNull(erro);
        Assert.Equal(CodigosDeGarantia.OperacaoInvalida, erro!.Code);
    }

    [Fact]
    public async Task Acionar_recusa_garantia_de_outra_OS()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var original = banco.OsEntregue(db, 2006, DateTime.UtcNow.AddDays(-20));
        var outra = banco.OsEntregue(db, 2007, DateTime.UtcNow.AddDays(-3));
        await db.SaveChangesAsync();

        s.Porta.Itens[outra.Id] = [GarantiaBanco.Item("Item de outra OS", dias: 90, km: 10_000)];
        await s.Garantias.GerarDaEntregaAsync(banco.TenantId, outra.Id, null, "Teste", default);
        await s.Uow.CommitAsync(default);
        var daOutra = await db.ServiceWarranties.SingleAsync();

        var retorno = banco.OsDeRetorno(db, 2008, original.Id);
        await db.SaveChangesAsync();

        var (_, erro) = await s.Garantias.RegistrarRetornoAsync(
            banco.TenantId, retorno.Id, [daOutra.Id], null, "Recepção", default);

        Assert.NotNull(erro);
        Assert.Equal(CodigosDeGarantia.Validacao, erro!.Code);
    }

    [Fact]
    public async Task Acionar_sem_garantia_vigente_explica_o_motivo()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var original = banco.OsEntregue(db, 2009, DateTime.UtcNow.AddYears(-2));
        await db.SaveChangesAsync();
        s.Porta.Itens[original.Id] = [GarantiaBanco.Item("Pastilhas", dias: 90, km: 10_000)];
        await s.Garantias.GerarDaEntregaAsync(banco.TenantId, original.Id, null, "Teste", default);
        await s.Uow.CommitAsync(default);

        var vencida = await db.ServiceWarranties.SingleAsync();
        vencida.Status = WarrantyStatus.Expired;
        await db.SaveChangesAsync();

        var retorno = banco.OsDeRetorno(db, 2010, original.Id);
        await db.SaveChangesAsync();

        var (_, erro) = await s.Garantias.RegistrarRetornoAsync(banco.TenantId, retorno.Id, null, null, "Recepção", default);

        Assert.NotNull(erro);
        Assert.Equal(CodigosDeGarantia.OperacaoInvalida, erro!.Code);
        Assert.DoesNotContain(GarantiaEventKeys.Claimed, s.Despachante.Chaves);
    }

    [Fact]
    public async Task Garantia_vira_Claimed_quando_o_retorno_e_entregue()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var original = banco.OsEntregue(db, 2011, DateTime.UtcNow.AddDays(-10));
        await db.SaveChangesAsync();
        s.Porta.Itens[original.Id] = [GarantiaBanco.Item("Pastilhas", dias: 90, km: 10_000)];
        await s.Garantias.GerarDaEntregaAsync(banco.TenantId, original.Id, null, "Teste", default);
        await s.Uow.CommitAsync(default);

        var retorno = banco.OsDeRetorno(db, 2012, original.Id);
        await db.SaveChangesAsync();
        await s.Garantias.RegistrarRetornoAsync(banco.TenantId, retorno.Id, null, null, "Recepção", default);
        await s.Uow.CommitAsync(default);

        // Ainda aberto: nada muda.
        Assert.Equal(0, await s.Garantias.ConcluirAcionamentosAsync(banco.TenantId, default));

        retorno.Status = ServiceOrderStatus.Delivered;
        retorno.DeliveredAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        Assert.Equal(1, await s.Garantias.ConcluirAcionamentosAsync(banco.TenantId, default));
        await s.Uow.CommitAsync(default);
        Assert.Equal(WarrantyStatus.Claimed, (await db.ServiceWarranties.SingleAsync()).Status);
    }

    // ═════════════════════════ Expiração (RN-27) ═════════════════════════

    [Fact]
    public async Task Expira_por_data()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var g = NovaGarantia(db, banco, ate: new DateOnly(2026, 12, 1), ateKm: 900_000);
        await db.SaveChangesAsync();

        Assert.Equal(1, await s.Garantias.ExpirarVencidasAsync(banco.TenantId, new DateOnly(2026, 12, 2), default));
        await s.Uow.CommitAsync(default);
        Assert.Equal(WarrantyStatus.Expired, (await db.ServiceWarranties.FirstAsync(x => x.Id == g.Id)).Status);
    }

    [Fact]
    public async Task Nao_expira_no_ultimo_dia_do_prazo()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        NovaGarantia(db, banco, ate: new DateOnly(2026, 12, 1), ateKm: 900_000);
        await db.SaveChangesAsync();

        Assert.Equal(0, await s.Garantias.ExpirarVencidasAsync(banco.TenantId, new DateOnly(2026, 12, 1), default));
    }

    [Fact]
    public async Task Expira_por_km_mesmo_dentro_do_prazo()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        // Veículo com 146.900 km (fábrica do banco de teste): limite abaixo disso já venceu.
        NovaGarantia(db, banco, ate: DateOnly.FromDateTime(DateTime.UtcNow).AddYears(1), ateKm: 140_000);
        await db.SaveChangesAsync();

        Assert.Equal(1, await s.Garantias.ExpirarVencidasAsync(banco.TenantId, DateOnly.FromDateTime(DateTime.UtcNow), default));
        await s.Uow.CommitAsync(default);
        Assert.Equal(WarrantyStatus.Expired, (await db.ServiceWarranties.SingleAsync()).Status);
    }

    [Fact]
    public async Task Expiracao_nao_mexe_em_anulada_nem_acionada()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var anulada = NovaGarantia(db, banco, ate: new DateOnly(2020, 1, 1), ateKm: null);
        anulada.Status = WarrantyStatus.Void;
        anulada.VoidReason = "Uso indevido";
        var acionada = NovaGarantia(db, banco, ate: new DateOnly(2020, 1, 1), ateKm: null);
        acionada.Status = WarrantyStatus.Claimed;
        await db.SaveChangesAsync();

        Assert.Equal(0, await s.Garantias.ExpirarVencidasAsync(banco.TenantId, DateOnly.FromDateTime(DateTime.UtcNow), default));
    }

    // ═════════════════════════ A vencer (para `lembretes`) ═════════════════════════

    [Fact]
    public async Task A_vencer_traz_so_vigentes_dentro_da_janela_e_sem_aviso()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var dentro = NovaGarantia(db, banco, ate: hoje.AddDays(9), ateKm: null, descricao: "Dentro da janela");
        NovaGarantia(db, banco, ate: hoje.AddDays(30), ateKm: null, descricao: "Fora da janela");
        var avisada = NovaGarantia(db, banco, ate: hoje.AddDays(5), ateKm: null, descricao: "Já avisada");
        avisada.ExpiringNotifiedAt = DateTime.UtcNow.AddDays(-1);
        var vencida = NovaGarantia(db, banco, ate: hoje.AddDays(-1), ateKm: null, descricao: "Já venceu");
        vencida.Status = WarrantyStatus.Expired;
        await db.SaveChangesAsync();

        var aVencer = await s.Garantias.AVencerAsync(banco.TenantId, WarrantyService.JanelaDeAvisoEmDias, default);

        Assert.Single(aVencer);
        Assert.Equal(dentro.Id, aVencer[0].Garantia.Id);
        Assert.Equal("Civic", aVencer[0].Veiculo);
        Assert.Equal("ABC1D23", aVencer[0].Placa);
        Assert.Equal(9, aVencer[0].DiasParaVencer);
    }

    [Fact]
    public async Task Marcar_aviso_sai_da_fila_na_proxima_rodada()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var g = NovaGarantia(db, banco, ate: hoje.AddDays(3), ateKm: null);
        await db.SaveChangesAsync();

        Assert.Single(await s.Garantias.AVencerAsync(banco.TenantId, 15, default));

        Assert.Equal(1, await s.Garantias.MarcarAvisoDeVencimentoAsync(banco.TenantId, [g.Id], default));
        await s.Uow.CommitAsync(default);

        Assert.Empty(await s.Garantias.AVencerAsync(banco.TenantId, 15, default));
        // Segunda marcação não conta de novo (dedupe 1×/garantia).
        Assert.Equal(0, await s.Garantias.MarcarAvisoDeVencimentoAsync(banco.TenantId, [g.Id], default));
    }

    [Fact]
    public async Task Garantia_de_outro_tenant_nao_aparece()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.NovoSemTenant();

        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        db.ServiceWarranties.Add(new ServiceWarranty
        {
            TenantId = banco.OutroTenantId,
            ServiceOrderId = Guid.CreateVersion7(),
            QuoteItemId = Guid.CreateVersion7(),
            VehicleId = Guid.CreateVersion7(),
            CustomerId = Guid.CreateVersion7(),
            Description = "Garantia da outra oficina",
            StartsAt = hoje.AddDays(-10),
            EndsAt = hoje.AddDays(5),
            StartKm = 1,
        });
        await db.SaveChangesAsync();

        using var doTenant = banco.Novo();
        var s = banco.Montar(doTenant);
        Assert.Empty(await s.Garantias.AVencerAsync(banco.TenantId, 15, default));
        Assert.Equal(0, await s.Garantias.ExpirarVencidasAsync(banco.TenantId, hoje.AddYears(5), default));
    }

    // ═════════════════════════ Edição e anulação (API §12) ═════════════════════════

    [Fact]
    public async Task Anular_exige_motivo_e_grava_VoidReason()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var g = NovaGarantia(db, banco, ate: DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30), ateKm: null);
        await db.SaveChangesAsync();

        var (semMotivo, erro) = await s.Garantias.AtualizarAsync(new PedidoDeEdicaoDeGarantia(
            banco.TenantId, g.Id, Status: WarrantyStatus.Void), default);
        Assert.Null(semMotivo);
        Assert.Equal(CodigosDeGarantia.Validacao, erro!.Code);

        var (anulada, semErro) = await s.Garantias.AtualizarAsync(new PedidoDeEdicaoDeGarantia(
            banco.TenantId, g.Id, Status: WarrantyStatus.Void, Motivo: "Peça fornecida pelo cliente"), default);
        await s.Uow.CommitAsync(default);

        Assert.Null(semErro);
        Assert.Equal(WarrantyStatus.Void, anulada!.Status);
        Assert.Equal("Peça fornecida pelo cliente", anulada.VoidReason);

        var log = await db.ActivityLogs.FirstOrDefaultAsync(l => l.Action == "garantia.anulada");
        Assert.NotNull(log);
        Assert.True(log!.Highlight);
    }

    [Fact]
    public async Task Nao_anula_garantia_ja_acionada()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var g = NovaGarantia(db, banco, ate: DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30), ateKm: null);
        g.Status = WarrantyStatus.Claimed;
        await db.SaveChangesAsync();

        var (_, erro) = await s.Garantias.AtualizarAsync(new PedidoDeEdicaoDeGarantia(
            banco.TenantId, g.Id, Status: WarrantyStatus.Void, Motivo: "Tanto faz"), default);

        Assert.Equal(CodigosDeGarantia.OperacaoInvalida, erro!.Code);
    }

    [Fact]
    public async Task So_Void_e_aceito_como_status_na_edicao()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var g = NovaGarantia(db, banco, ate: DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30), ateKm: null);
        await db.SaveChangesAsync();

        var (_, erro) = await s.Garantias.AtualizarAsync(new PedidoDeEdicaoDeGarantia(
            banco.TenantId, g.Id, Status: WarrantyStatus.Claimed), default);

        Assert.Equal(CodigosDeGarantia.Validacao, erro!.Code);
    }

    [Fact]
    public async Task Estender_prazo_revive_garantia_vencida()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var g = NovaGarantia(db, banco, ate: DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-5), ateKm: null);
        g.Status = WarrantyStatus.Expired;
        g.ExpiringNotifiedAt = DateTime.UtcNow.AddDays(-20);
        await db.SaveChangesAsync();

        var novoFim = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30);
        var (atualizada, erro) = await s.Garantias.AtualizarAsync(new PedidoDeEdicaoDeGarantia(
            banco.TenantId, g.Id, AteData: novoFim), default);
        await s.Uow.CommitAsync(default);

        Assert.Null(erro);
        Assert.Equal(WarrantyStatus.Active, atualizada!.Status);
        Assert.Equal(novoFim, atualizada.EndsAt);
        // Prazo novo é aviso novo: o cliente pode ser avisado de novo antes do novo vencimento.
        Assert.Null(atualizada.ExpiringNotifiedAt);
    }

    [Fact]
    public async Task Validade_nao_pode_ser_anterior_a_entrega()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var g = NovaGarantia(db, banco, ate: DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30), ateKm: null);
        await db.SaveChangesAsync();

        var (_, erroData) = await s.Garantias.AtualizarAsync(new PedidoDeEdicaoDeGarantia(
            banco.TenantId, g.Id, AteData: g.StartsAt.AddDays(-1)), default);
        Assert.Equal(CodigosDeGarantia.Validacao, erroData!.Code);

        var (_, erroKm) = await s.Garantias.AtualizarAsync(new PedidoDeEdicaoDeGarantia(
            banco.TenantId, g.Id, AteKm: g.StartKm - 1), default);
        Assert.Equal(CodigosDeGarantia.Validacao, erroKm!.Code);
    }

    [Fact]
    public async Task Garantia_sem_prazo_e_sem_km_e_recusada()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var g = NovaGarantia(db, banco, ate: DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30), ateKm: 200_000);
        await db.SaveChangesAsync();

        var (_, erro) = await s.Garantias.AtualizarAsync(new PedidoDeEdicaoDeGarantia(
            banco.TenantId, g.Id, LimparAteData: true, LimparAteKm: true), default);

        Assert.Equal(CodigosDeGarantia.Validacao, erro!.Code);
    }

    [Fact]
    public async Task Editar_termos_grava_e_registra_no_historico()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var g = NovaGarantia(db, banco, ate: DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30), ateKm: null);
        await db.SaveChangesAsync();

        var (atualizada, erro) = await s.Garantias.AtualizarAsync(new PedidoDeEdicaoDeGarantia(
            banco.TenantId, g.Id, Termos: "Válida com revisão em dia."), default);
        await s.Uow.CommitAsync(default);

        Assert.Null(erro);
        Assert.Equal("Válida com revisão em dia.", atualizada!.Terms);
        Assert.NotNull(await db.ActivityLogs.FirstOrDefaultAsync(l => l.Action == "garantia.editada"));
    }

    [Fact]
    public async Task Garantia_inexistente_da_nao_encontrado()
    {
        using var banco = new GarantiaBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var (_, erro) = await s.Garantias.AtualizarAsync(new PedidoDeEdicaoDeGarantia(
            banco.TenantId, Guid.CreateVersion7(), Termos: "x"), default);

        Assert.Equal(CodigosDeGarantia.NaoEncontrado, erro!.Code);
    }

    // ───────────────────────── Apoio ─────────────────────────

    /// <summary>
    /// Garantia vigente já pronta no banco, sem passar pela geração: os testes de expiração, aviso e
    /// edição não precisam de OS nem de itens de orçamento, só da linha com prazo e km.
    /// </summary>
    private static ServiceWarranty NovaGarantia(MareAuto.Infrastructure.Data.AppDbContext db, GarantiaBanco banco,
        DateOnly ate, int? ateKm, string descricao = "Pastilhas de freio")
    {
        var g = new ServiceWarranty
        {
            TenantId = banco.TenantId,
            ServiceOrderId = Guid.CreateVersion7(),
            QuoteItemId = Guid.CreateVersion7(),
            VehicleId = banco.VeiculoId,
            CustomerId = banco.ClienteId,
            Description = descricao,
            StartsAt = ate.AddDays(-90),
            EndsAt = ate,
            StartKm = 100_000,
            EndKm = ateKm,
            Status = WarrantyStatus.Active,
        };
        db.ServiceWarranties.Add(g);
        return g;
    }
}
