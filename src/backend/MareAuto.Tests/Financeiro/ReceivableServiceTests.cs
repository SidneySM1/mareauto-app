using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Services.Finance;
using MareAuto.Infrastructure.Services.Finance.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Financeiro;

/// <summary>
/// "Pagar depois", quitação e cobrança (FIN-02/FIN-03). O que está travado aqui: a divisão do saldo
/// em parcelas que SOMAM o saldo (centavo da sobra na última), a idempotência do acordo, a liberação
/// da entrega por <c>PaymentStatus=Later</c>, a quitação que vira pagamento de verdade, o recorte
/// D+3/D+10 do aviso e o teto de 2 avisos.
/// </summary>
public class ReceivableServiceTests
{
    // ═════════════════════════ Pagar depois (FIN-02) ═════════════════════════

    [Fact]
    public async Task Pagar_depois_cria_as_parcelas_libera_a_entrega_e_avisa_o_cliente()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1101, 900m);
        await db.SaveChangesAsync();

        var (parcelas, erro) = await s.Parcelas.PagarDepoisAsync(new PedidoDePagarDepois(
            banco.TenantId, os.Id, Quantidade: 3,
            PrimeiroVencimento: new DateOnly(2027, 1, 10),
            Observacao: "Cliente antigo.",
            AtorId: banco.GerenteId, AtorNome: "Gerente Teste"), default);

        Assert.Null(erro);
        Assert.Equal(3, parcelas.Count);
        Assert.Equal(900m, parcelas.Sum(p => p.Amount));
        Assert.Equal([300m, 300m, 300m], parcelas.Select(p => p.Amount));
        Assert.Equal([1, 2, 3], parcelas.Select(p => p.InstallmentNumber));
        Assert.All(parcelas, p => Assert.Equal(3, p.InstallmentCount));
        Assert.All(parcelas, p => Assert.Equal(banco.GerenteId, p.AuthorizedById));
        Assert.Equal(new DateOnly(2027, 3, 10), parcelas[2].DueDate);

        // É esta linha que libera T26 (RN-26) — e com saldo ainda em aberto.
        Assert.Equal(PaymentStatus.Later, os.PaymentStatus);
        Assert.Equal(0m, os.PaidTotal);
        Assert.True(FinanceiroBanco.EntregaLiberada(os, financeiroLigado: true));

        Assert.Contains(FinanceiroEventKeys.PaymentPending, s.Despachante.Chaves);
        var evento = s.Despachante.Ultimo(FinanceiroEventKeys.PaymentPending)!;
        Assert.Equal(900m, evento.Variables["pagamento.valor"]);
        Assert.Equal(new DateOnly(2027, 1, 10), evento.Variables["parcela.vencimento"]);
        Assert.Equal("Gerente Teste", evento.Variables["usuario.nome"]);
        // Sem PIX configurado o copia-e-cola vai vazio e o template simplesmente não mostra nada.
        Assert.Equal(string.Empty, evento.Variables["pagamento.pix"]);
    }

    [Fact]
    public async Task Divisao_joga_o_centavo_da_sobra_na_ultima_parcela()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1102, 1000m);
        await db.SaveChangesAsync();

        var (parcelas, _) = await s.Parcelas.PagarDepoisAsync(new PedidoDePagarDepois(
            banco.TenantId, os.Id, Quantidade: 3, AtorId: banco.GerenteId), default);

        // 1000 / 3 = 333,33 → a última leva 333,34 para somar exatamente 1000.
        Assert.Equal([333.33m, 333.33m, 333.34m], parcelas.Select(p => p.Amount));
        Assert.Equal(1000m, parcelas.Sum(p => p.Amount));
    }

    [Fact]
    public async Task Parcelas_informadas_precisam_somar_o_saldo()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1103, 500m);
        await db.SaveChangesAsync();

        var (_, erro) = await s.Parcelas.PagarDepoisAsync(new PedidoDePagarDepois(
            banco.TenantId, os.Id,
            Parcelas: [new ParcelaPedida(new DateOnly(2027, 1, 5), 200m)],
            AtorId: banco.GerenteId), default);

        Assert.Equal(CodigosDoFinanceiro.Validacao, erro!.Code);

        var (ok, semErro) = await s.Parcelas.PagarDepoisAsync(new PedidoDePagarDepois(
            banco.TenantId, os.Id,
            Parcelas:
            [
                new ParcelaPedida(new DateOnly(2027, 2, 5), 200m),
                new ParcelaPedida(new DateOnly(2027, 1, 5), 300m),
            ],
            AtorId: banco.GerenteId), default);

        Assert.Null(semErro);
        // Ordenadas por vencimento, independente da ordem em que a tela mandou.
        Assert.Equal([300m, 200m], ok.Select(p => p.Amount));
    }

    [Fact]
    public async Task Pagar_depois_desconta_o_que_ja_foi_pago()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1104, 1000m);
        await db.SaveChangesAsync();

        await s.Pagamentos.RegistrarAsync(new PedidoDePagamento(
            banco.TenantId, os.Id, PaymentKind.Settlement, PaymentMethod.Pix, 400m), default);

        var (parcelas, _) = await s.Parcelas.PagarDepoisAsync(new PedidoDePagarDepois(
            banco.TenantId, os.Id, Quantidade: 2, AtorId: banco.GerenteId), default);

        Assert.Equal(600m, parcelas.Sum(p => p.Amount));
        // Pago em parte E com acordo: o acordo é o que explica a saída do carro (RN-26).
        Assert.Equal(PaymentStatus.Later, os.PaymentStatus);
    }

    [Fact]
    public async Task Pagar_depois_e_idempotente()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1105, 600m);
        await db.SaveChangesAsync();

        var (primeiro, _) = await s.Parcelas.PagarDepoisAsync(new PedidoDePagarDepois(
            banco.TenantId, os.Id, Quantidade: 2, AtorId: banco.GerenteId), default);
        var (segundo, erro) = await s.Parcelas.PagarDepoisAsync(new PedidoDePagarDepois(
            banco.TenantId, os.Id, Quantidade: 5, AtorId: banco.GerenteId), default);

        Assert.Null(erro);
        Assert.Equal(2, segundo.Count);
        Assert.Equal(primeiro.Select(p => p.Id).OrderBy(i => i), segundo.Select(p => p.Id).OrderBy(i => i));
        Assert.Equal(2, await db.Receivables.CountAsync());
    }

    [Fact]
    public async Task Os_quitada_nao_aceita_pagar_depois()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1106, 300m);
        await db.SaveChangesAsync();

        await s.Pagamentos.RegistrarAsync(new PedidoDePagamento(
            banco.TenantId, os.Id, PaymentKind.Settlement, PaymentMethod.Pix, 300m), default);

        var (_, erro) = await s.Parcelas.PagarDepoisAsync(new PedidoDePagarDepois(
            banco.TenantId, os.Id, Quantidade: 2, AtorId: banco.GerenteId), default);

        Assert.Equal(CodigosDoFinanceiro.OperacaoInvalida, erro!.Code);
    }

    // ═════════════════════════ Quitação ═════════════════════════

    [Fact]
    public async Task Quitar_registra_pagamento_e_fecha_a_parcela()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1107, 400m);
        await db.SaveChangesAsync();

        var (parcelas, _) = await s.Parcelas.PagarDepoisAsync(new PedidoDePagarDepois(
            banco.TenantId, os.Id, Quantidade: 1, AtorId: banco.GerenteId), default);
        var parcela = parcelas[0];

        var (quitada, pagamento, erro) = await s.Parcelas.QuitarAsync(new PedidoDeQuitacao(
            banco.TenantId, parcela.Id, PaymentMethod.Pix, AtorId: banco.GerenteId), default);

        Assert.Null(erro);
        Assert.Equal(ReceivableStatus.Paid, quitada!.Status);
        Assert.Equal(400m, quitada.PaidAmount);
        Assert.Equal(0m, quitada.Saldo);
        Assert.NotNull(quitada.PaidAt);

        Assert.Equal(parcela.Id, pagamento!.ReceivableId);
        Assert.Equal(400m, os.PaidTotal);
        // Sem parcela em aberto e quitada: deixa de ser "Later".
        Assert.Equal(PaymentStatus.Paid, os.PaymentStatus);
    }

    [Fact]
    public async Task Quitacao_parcial_mantem_a_parcela_aberta()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1108, 500m);
        await db.SaveChangesAsync();

        var (parcelas, _) = await s.Parcelas.PagarDepoisAsync(new PedidoDePagarDepois(
            banco.TenantId, os.Id, Quantidade: 1,
            PrimeiroVencimento: DateOnly.FromDateTime(DateTime.UtcNow).AddDays(20),
            AtorId: banco.GerenteId), default);

        var (parcela, _, erro) = await s.Parcelas.QuitarAsync(new PedidoDeQuitacao(
            banco.TenantId, parcelas[0].Id, PaymentMethod.Cash, Valor: 200m), default);

        Assert.Null(erro);
        Assert.Equal(ReceivableStatus.Pending, parcela!.Status);
        Assert.Equal(300m, parcela.Saldo);
        Assert.Equal(PaymentStatus.Later, os.PaymentStatus);
    }

    [Fact]
    public async Task Quitar_acima_do_saldo_da_parcela_e_recusado()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1109, 500m);
        await db.SaveChangesAsync();

        var (parcelas, _) = await s.Parcelas.PagarDepoisAsync(new PedidoDePagarDepois(
            banco.TenantId, os.Id, Quantidade: 2, AtorId: banco.GerenteId), default);

        var (_, _, erro) = await s.Parcelas.QuitarAsync(new PedidoDeQuitacao(
            banco.TenantId, parcelas[0].Id, PaymentMethod.Pix, Valor: 400m), default);

        Assert.Equal(CodigosDoFinanceiro.Validacao, erro!.Code);
    }

    [Fact]
    public async Task Estorno_de_parcela_quitada_reabre_a_parcela()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1110, 250m);
        await db.SaveChangesAsync();

        var (parcelas, _) = await s.Parcelas.PagarDepoisAsync(new PedidoDePagarDepois(
            banco.TenantId, os.Id, Quantidade: 1,
            PrimeiroVencimento: DateOnly.FromDateTime(DateTime.UtcNow).AddDays(15),
            AtorId: banco.GerenteId), default);

        var (_, pagamento, _) = await s.Parcelas.QuitarAsync(new PedidoDeQuitacao(
            banco.TenantId, parcelas[0].Id, PaymentMethod.Pix), default);
        Assert.Equal(ReceivableStatus.Paid, parcelas[0].Status);

        await s.Pagamentos.EstornarAsync(banco.TenantId, pagamento!.Id, "Cheque devolvido.",
            banco.GerenteId, "Gerente", default);

        Assert.Equal(0m, parcelas[0].PaidAmount);
        Assert.Equal(ReceivableStatus.Pending, parcelas[0].Status);
        Assert.Equal(PaymentStatus.Later, os.PaymentStatus);
    }

    // ═════════════════════════ Cancelamento ═════════════════════════

    [Fact]
    public async Task Cancelar_a_unica_parcela_tira_a_os_de_later()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1111, 300m);
        await db.SaveChangesAsync();

        var (parcelas, _) = await s.Parcelas.PagarDepoisAsync(new PedidoDePagarDepois(
            banco.TenantId, os.Id, Quantidade: 1, AtorId: banco.GerenteId), default);
        Assert.Equal(PaymentStatus.Later, os.PaymentStatus);

        var (cancelada, erro) = await s.Parcelas.CancelarAsync(banco.TenantId, parcelas[0].Id,
            "Acordo refeito com o cliente.", banco.GerenteId, "Gerente", default);

        Assert.Null(erro);
        Assert.Equal(ReceivableStatus.Cancelled, cancelada!.Status);
        Assert.Equal(PaymentStatus.Pending, os.PaymentStatus);
        // E um acordo novo pode nascer — é por isso que não há índice único em (OS, número).
        var (novas, erroNovo) = await s.Parcelas.PagarDepoisAsync(new PedidoDePagarDepois(
            banco.TenantId, os.Id, Quantidade: 2, AtorId: banco.GerenteId), default);
        Assert.Null(erroNovo);
        Assert.Equal(2, novas.Count);
    }

    // ═════════════════════════ Inadimplência (FIN-03) ═════════════════════════

    [Fact]
    public async Task Job_vira_pending_em_overdue_e_avisa_em_d3_e_d10()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        var hoje = new DateOnly(2027, 1, 20);

        var os = banco.OsPronta(db, 1200, 1000m);
        await db.SaveChangesAsync();

        // Uma de cada: vence hoje, D+3, D+10 e D+5 (que não é dia de aviso).
        var noPrazo = Parcela(db, banco, os.Id, hoje, 100m, 1);
        var d3 = Parcela(db, banco, os.Id, hoje.AddDays(-3), 200m, 2);
        var d10 = Parcela(db, banco, os.Id, hoje.AddDays(-10), 300m, 3);
        var d5 = Parcela(db, banco, os.Id, hoje.AddDays(-5), 400m, 4);
        await db.SaveChangesAsync();

        var viradas = await s.Parcelas.MarcarVencidasAsync(banco.TenantId, hoje, default);
        Assert.Equal(3, viradas);
        Assert.Equal(ReceivableStatus.Pending, noPrazo.Status);
        Assert.Equal(ReceivableStatus.Overdue, d3.Status);
        Assert.Equal(ReceivableStatus.Overdue, d10.Status);
        Assert.Equal(ReceivableStatus.Overdue, d5.Status);

        var aAvisar = await s.Parcelas.ParaAvisarAsync(banco.TenantId, hoje, default);
        Assert.Equal(2, aAvisar.Count);
        Assert.Contains(d3.Id, aAvisar.Select(p => p.Id));
        Assert.Contains(d10.Id, aAvisar.Select(p => p.Id));
        Assert.DoesNotContain(d5.Id, aAvisar.Select(p => p.Id));

        foreach (var parcela in aAvisar)
            Assert.True(await s.Parcelas.PrepararAvisoAsync(parcela, manual: false, default));

        await s.Uow.CommitAsync(default);

        Assert.Equal(2, s.Despachante.Chaves.Count(k => k == FinanceiroEventKeys.ReceivableOverdue));
        Assert.Equal(1, d3.RemindersSent);
        Assert.NotNull(d3.LastReminderAt);

        // Rodar de novo não manda outro aviso. A guarda tem DOIS critérios, e aqui só o segundo
        // morde: `hoje` é um dia FIXO de 2027 e `LastReminderAt` foi gravado com o relógio real, ou
        // seja, num dia ANTERIOR a `hoje` — a comparação por dia passaria. O que segura é a janela de
        // 20 h (`ReceivableService.JanelaDoAviso`). Não é detalhe de teste: num tenant em fuso à
        // frente do UTC os dois valores discordam de um dia inteiro em produção, e sem a janela o
        // cliente receberia a mesma cobrança de hora em hora.
        var denovo = await s.Parcelas.ParaAvisarAsync(banco.TenantId, hoje, default);
        Assert.Empty(denovo);
    }

    [Fact]
    public async Task Aviso_nao_repete_quando_o_dia_local_e_o_utc_discordam()
    {
        // O buraco que a janela de 20 h fecha, isolado: aviso gravado "ontem" em UTC e um `hoje`
        // local à frente. A comparação por dia libera; a janela não.
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1);

        var os = banco.OsPronta(db, 1206, 500m);
        await db.SaveChangesAsync();

        var parcela = Parcela(db, banco, os.Id, hoje.AddDays(-3), 500m, 1);
        parcela.Status = ReceivableStatus.Overdue;
        parcela.RemindersSent = 1;
        parcela.LastReminderAt = DateTime.UtcNow.AddHours(-2);
        await db.SaveChangesAsync();

        Assert.Empty(await s.Parcelas.ParaAvisarAsync(banco.TenantId, hoje, default));

        // Passada a janela E virado o dia, o segundo aviso (D+10) sai normalmente.
        parcela.LastReminderAt = DateTime.UtcNow.AddDays(-7);
        parcela.DueDate = hoje.AddDays(-10);
        await db.SaveChangesAsync();

        var aAvisar = await s.Parcelas.ParaAvisarAsync(banco.TenantId, hoje, default);
        Assert.Single(aAvisar);
        Assert.Equal(parcela.Id, aAvisar[0].Id);
    }

    [Fact]
    public async Task Terceiro_aviso_nao_sai()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        var hoje = new DateOnly(2027, 2, 15);

        var os = banco.OsPronta(db, 1201, 500m);
        await db.SaveChangesAsync();

        var parcela = Parcela(db, banco, os.Id, hoje.AddDays(-10), 500m, 1);
        parcela.RemindersSent = ReceivableService.MaxAvisos;
        parcela.Status = ReceivableStatus.Overdue;
        await db.SaveChangesAsync();

        var aAvisar = await s.Parcelas.ParaAvisarAsync(banco.TenantId, hoje, default);
        Assert.Empty(aAvisar);
    }

    [Fact]
    public async Task Cobranca_manual_sai_mesmo_fora_de_d3_e_d10_e_ignora_dedupe()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1202, 500m);
        await db.SaveChangesAsync();

        var parcela = Parcela(db, banco, os.Id, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-7), 500m, 1);
        parcela.Status = ReceivableStatus.Overdue;
        await db.SaveChangesAsync();

        var (cobrada, erro) = await s.Parcelas.CobrarAsync(banco.TenantId, parcela.Id,
            banco.GerenteId, "Gerente", default);

        Assert.Null(erro);
        Assert.Equal(1, cobrada!.RemindersSent);

        var evento = s.Despachante.Ultimo(FinanceiroEventKeys.ReceivableOverdue)!;
        Assert.True(evento.Variables.ContainsKey(DomainEventKeys.IgnorarDedupe));
        Assert.Equal(500m, evento.Variables["parcela.valor"]);
    }

    [Fact]
    public async Task Nao_cobra_parcela_quitada()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1203, 100m);
        await db.SaveChangesAsync();

        var parcela = Parcela(db, banco, os.Id, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-5), 100m, 1);
        parcela.PaidAmount = 100m;
        parcela.Status = ReceivableStatus.Paid;
        await db.SaveChangesAsync();

        var (_, erro) = await s.Parcelas.CobrarAsync(banco.TenantId, parcela.Id, banco.GerenteId, "Gerente", default);
        Assert.Equal(CodigosDoFinanceiro.OperacaoInvalida, erro!.Code);
    }

    [Fact]
    public async Task Job_nao_roda_com_o_modulo_desligado()
    {
        using var banco = new FinanceiroBanco(cfg => cfg.FinanceEnabled = false);
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1204, 500m);
        await db.SaveChangesAsync();
        var parcela = Parcela(db, banco, os.Id, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-3), 500m, 1);
        await db.SaveChangesAsync();

        var job = new ReceivableOverdueJob(db, s.Uow, s.Parcelas, NullLogger<ReceivableOverdueJob>.Instance);
        await job.RunAsync(banco.TenantId, DateTime.UtcNow, default);

        Assert.Equal(ReceivableStatus.Pending, parcela.Status);
        Assert.Empty(s.Despachante.Chaves);
    }

    [Fact]
    public async Task Job_marca_e_avisa_num_tick()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);

        var os = banco.OsPronta(db, 1205, 500m);
        await db.SaveChangesAsync();
        var parcela = Parcela(db, banco, os.Id, hoje.AddDays(-3), 500m, 1);
        await db.SaveChangesAsync();

        var job = new ReceivableOverdueJob(db, s.Uow, s.Parcelas, NullLogger<ReceivableOverdueJob>.Instance);
        Assert.Equal("finance.receivable_overdue", job.Key);
        await job.RunAsync(banco.TenantId, DateTime.UtcNow, default);

        Assert.Equal(ReceivableStatus.Overdue, parcela.Status);
        Assert.Equal(1, parcela.RemindersSent);
        Assert.Contains(FinanceiroEventKeys.ReceivableOverdue, s.Despachante.Chaves);
    }

    // ═════════════════════════ apoio ═════════════════════════

    private static Receivable Parcela(Microsoft.EntityFrameworkCore.DbContext db, FinanceiroBanco banco,
        Guid osId, DateOnly vencimento, decimal valor, int numero)
    {
        var parcela = new Receivable
        {
            TenantId = banco.TenantId,
            ServiceOrderId = osId,
            CustomerId = banco.ClienteId,
            InstallmentNumber = numero,
            InstallmentCount = 1,
            DueDate = vencimento,
            Amount = valor,
            Status = ReceivableStatus.Pending,
            AuthorizedById = banco.GerenteId,
        };
        db.Add(parcela);
        return parcela;
    }
}
