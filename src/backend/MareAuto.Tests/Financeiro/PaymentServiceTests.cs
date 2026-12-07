using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Services.Finance;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Financeiro;

/// <summary>
/// Recebimentos e a derivação de <c>PaymentStatus</c> (FIN-01; RN-26). O que está travado aqui:
/// a tabela de derivação inteira, o efeito do pagamento no agregado da OS, o cartão com taxa (bruto
/// × líquido), o troco que NÃO abate saldo, o sinal, o estorno que não apaga nada, e as chaves de
/// evento publicadas.
/// </summary>
public class PaymentServiceTests
{
    // ═════════════════════════ Derivação (RN-26) ═════════════════════════

    [Theory]
    // módulo desligado vence tudo: a OS fica fora do assunto
    [InlineData(1000, 1000, false, false, PaymentStatus.NotApplicable)]
    [InlineData(1000, 0, true, false, PaymentStatus.NotApplicable)]
    // quitado (inclusive pago a mais, que acontece com troco lançado errado)
    [InlineData(1000, 1000, false, true, PaymentStatus.Paid)]
    [InlineData(1000, 1200, false, true, PaymentStatus.Paid)]
    // total zero: não há saldo, logo não há pendência
    [InlineData(0, 0, false, true, PaymentStatus.Paid)]
    // acordo em aberto vence "parcial": é o acordo que explica por que o carro saiu
    [InlineData(1000, 0, true, true, PaymentStatus.Later)]
    [InlineData(1000, 400, true, true, PaymentStatus.Later)]
    // parcial e pendente
    [InlineData(1000, 400, false, true, PaymentStatus.Partial)]
    [InlineData(1000, 0, false, true, PaymentStatus.Pending)]
    public void Deriva_a_situacao_de_pagamento(decimal total, decimal pago, bool temParcela, bool ligado, PaymentStatus esperado) =>
        Assert.Equal(esperado, PaymentService.Derivar(total, pago, temParcela, ligado));

    // ═════════════════════════ Registro (FIN-01) ═════════════════════════

    [Fact]
    public async Task Pagamento_total_quita_a_os_e_publica_o_recibo()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1001, 600m);
        await db.SaveChangesAsync();

        var (pagamento, erro) = await s.Pagamentos.RegistrarAsync(new PedidoDePagamento(
            banco.TenantId, os.Id, PaymentKind.Settlement, PaymentMethod.Pix, 600m,
            AtorId: banco.GerenteId, AtorNome: "Gerente Teste"), default);

        Assert.Null(erro);
        Assert.NotNull(pagamento);
        Assert.Equal(600m, pagamento!.Amount);
        Assert.Equal(600m, pagamento.NetAmount);
        Assert.Equal(PaymentRecordStatus.Paid, pagamento.Status);

        Assert.Equal(600m, os.PaidTotal);
        Assert.Equal(PaymentStatus.Paid, os.PaymentStatus);
        Assert.Equal(0m, os.Saldo);

        Assert.Contains(FinanceiroEventKeys.PaymentReceived, s.Despachante.Chaves);
        var evento = s.Despachante.Ultimo(FinanceiroEventKeys.PaymentReceived)!;
        Assert.Equal(banco.ClienteId, evento.CustomerId);
        Assert.Equal(600m, evento.Variables["pagamento.valor"]);
        Assert.Equal("PIX", evento.Variables["pagamento.forma"]);
        Assert.Equal(1001, evento.Variables["os.numero"]);
    }

    [Fact]
    public async Task Pagamento_parcial_deixa_a_os_em_partial()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1002, 1000m);
        await db.SaveChangesAsync();

        await s.Pagamentos.RegistrarAsync(new PedidoDePagamento(
            banco.TenantId, os.Id, PaymentKind.Settlement, PaymentMethod.Cash, 400m), default);

        Assert.Equal(400m, os.PaidTotal);
        Assert.Equal(PaymentStatus.Partial, os.PaymentStatus);
        Assert.Equal(600m, os.Saldo);

        // E a entrega continua bloqueada: é o ponto de FIN-02.
        Assert.False(FinanceiroBanco.EntregaLiberada(os, financeiroLigado: true));
    }

    [Fact]
    public async Task Dois_pagamentos_somam_e_liberam_a_entrega()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1003, 1000m);
        await db.SaveChangesAsync();

        await s.Pagamentos.RegistrarAsync(new PedidoDePagamento(
            banco.TenantId, os.Id, PaymentKind.Advance, PaymentMethod.Pix, 300m), default);
        await s.Pagamentos.RegistrarAsync(new PedidoDePagamento(
            banco.TenantId, os.Id, PaymentKind.Settlement, PaymentMethod.Debit, 700m), default);

        Assert.Equal(1000m, os.PaidTotal);
        Assert.Equal(PaymentStatus.Paid, os.PaymentStatus);
        Assert.True(FinanceiroBanco.EntregaLiberada(os, financeiroLigado: true));

        var saldo = await s.Pagamentos.SaldoAsync(banco.TenantId, os.Id, default);
        Assert.NotNull(saldo);
        Assert.Equal(2, saldo!.Pagamentos.Count);
        Assert.Equal(1000m, saldo.Pago);
        Assert.Equal(0m, saldo.Saldo);
    }

    [Fact]
    public async Task Cartao_com_taxa_separa_bruto_de_liquido_sem_mexer_no_saldo()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1004, 1000m);
        await db.SaveChangesAsync();

        var (pagamento, erro) = await s.Pagamentos.RegistrarAsync(new PedidoDePagamento(
            banco.TenantId, os.Id, PaymentKind.Settlement, PaymentMethod.Credit, 1000m,
            Parcelas: 3, TaxaPercent: 4.99m), default);

        Assert.Null(erro);
        Assert.Equal(3, pagamento!.Installments);
        Assert.Equal(49.90m, pagamento.FeeAmount);
        Assert.Equal(950.10m, pagamento.NetAmount);

        // O CLIENTE quitou o bruto: a taxa é custo da oficina e não deixa saldo na OS.
        Assert.Equal(1000m, os.PaidTotal);
        Assert.Equal(PaymentStatus.Paid, os.PaymentStatus);
    }

    [Fact]
    public async Task Troco_fica_registrado_e_nao_abate_o_saldo()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1005, 180m);
        await db.SaveChangesAsync();

        var (pagamento, _) = await s.Pagamentos.RegistrarAsync(new PedidoDePagamento(
            banco.TenantId, os.Id, PaymentKind.Settlement, PaymentMethod.Cash, 180m, Troco: 20m), default);

        Assert.Equal(20m, pagamento!.ChangeGiven);
        Assert.Equal(180m, pagamento.Amount);
        Assert.Equal(180m, os.PaidTotal);
    }

    [Fact]
    public async Task Parcelamento_fora_do_credito_e_recusado()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1006, 300m);
        await db.SaveChangesAsync();

        var (pagamento, erro) = await s.Pagamentos.RegistrarAsync(new PedidoDePagamento(
            banco.TenantId, os.Id, PaymentKind.Settlement, PaymentMethod.Pix, 300m, Parcelas: 3), default);

        Assert.Null(pagamento);
        Assert.Equal(CodigosDoFinanceiro.Validacao, erro!.Code);
    }

    [Fact]
    public async Task Valor_zero_ou_negativo_e_recusado()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1007, 300m);
        await db.SaveChangesAsync();

        foreach (var valor in new[] { 0m, -50m })
        {
            var (_, erro) = await s.Pagamentos.RegistrarAsync(new PedidoDePagamento(
                banco.TenantId, os.Id, PaymentKind.Settlement, PaymentMethod.Pix, valor), default);
            Assert.Equal(CodigosDoFinanceiro.Validacao, erro!.Code);
        }
    }

    [Fact]
    public async Task Refund_nao_entra_pela_rota_de_pagamento()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1008, 300m);
        await db.SaveChangesAsync();

        var (_, erro) = await s.Pagamentos.RegistrarAsync(new PedidoDePagamento(
            banco.TenantId, os.Id, PaymentKind.Refund, PaymentMethod.Pix, 300m), default);

        Assert.Equal(CodigosDoFinanceiro.OperacaoInvalida, erro!.Code);
    }

    [Fact]
    public async Task Modulo_desligado_ainda_registra_mas_a_os_fica_not_applicable()
    {
        // A FLAG é guardada pelo ENDPOINT (403 modulo_desligado). Se algo chegar ao serviço com a
        // flag desligada — um job, uma migração de dados —, a situação derivada tem de refletir
        // "Financeiro desligado", senão a entrega passaria a cobrar pagamento sem o módulo.
        using var banco = new FinanceiroBanco(cfg => cfg.FinanceEnabled = false);
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1009, 500m);
        await db.SaveChangesAsync();

        var (pagamento, erro) = await s.Pagamentos.RegistrarAsync(new PedidoDePagamento(
            banco.TenantId, os.Id, PaymentKind.Settlement, PaymentMethod.Pix, 500m), default);

        Assert.Null(erro);
        Assert.NotNull(pagamento);
        Assert.Equal(500m, os.PaidTotal);
        Assert.Equal(PaymentStatus.NotApplicable, os.PaymentStatus);
        Assert.True(FinanceiroBanco.EntregaLiberada(os, financeiroLigado: false));
    }

    // ═════════════════════════ Sinal (ORC-07) ═════════════════════════

    [Fact]
    public async Task Sinal_sai_do_percentual_do_tenant_e_zera_depois_de_pago()
    {
        using var banco = new FinanceiroBanco(cfg => cfg.DepositPercentForParts = 30m);
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1010, 1000m);
        await db.SaveChangesAsync();

        var antes = await s.Pagamentos.SaldoAsync(banco.TenantId, os.Id, default);
        Assert.Equal(30m, antes!.SinalPercent);
        Assert.Equal(300m, antes.SinalValor);

        await s.Pagamentos.RegistrarAsync(new PedidoDePagamento(
            banco.TenantId, os.Id, PaymentKind.Advance, PaymentMethod.Pix, 300m), default);

        var depois = await s.Pagamentos.SaldoAsync(banco.TenantId, os.Id, default);
        Assert.Equal(0m, depois!.SinalValor);
        Assert.Equal(700m, depois.Saldo);
        Assert.Equal(PaymentStatus.Partial, depois.Situacao);
    }

    [Fact]
    public async Task Sem_percentual_configurado_nao_ha_sinal()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1011, 1000m);
        await db.SaveChangesAsync();

        var saldo = await s.Pagamentos.SaldoAsync(banco.TenantId, os.Id, default);
        Assert.Equal(0m, saldo!.SinalPercent);
        Assert.Equal(0m, saldo.SinalValor);
    }

    // ═════════════════════════ Estorno ═════════════════════════

    [Fact]
    public async Task Estorno_marca_o_original_cria_a_contrapartida_e_devolve_o_saldo()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1012, 500m);
        await db.SaveChangesAsync();

        var (pagamento, _) = await s.Pagamentos.RegistrarAsync(new PedidoDePagamento(
            banco.TenantId, os.Id, PaymentKind.Settlement, PaymentMethod.Pix, 500m), default);
        Assert.Equal(PaymentStatus.Paid, os.PaymentStatus);

        var (estorno, erro) = await s.Pagamentos.EstornarAsync(banco.TenantId, pagamento!.Id,
            "Cliente desistiu do serviço adicional.", banco.GerenteId, "Gerente Teste", default);

        Assert.Null(erro);
        Assert.Equal(PaymentKind.Refund, estorno!.Kind);
        Assert.Equal(pagamento.Id, estorno.RefundOfPaymentId);
        Assert.Equal(500m, estorno.Amount);

        // NADA é apagado: as duas linhas continuam na lista, e só o original muda de situação.
        Assert.Equal(PaymentRecordStatus.Refunded, pagamento.Status);
        Assert.Equal(2, await db.Payments.CountAsync());

        Assert.Equal(0m, os.PaidTotal);
        Assert.Equal(PaymentStatus.Pending, os.PaymentStatus);
        Assert.False(FinanceiroBanco.EntregaLiberada(os, financeiroLigado: true));
    }

    [Fact]
    public async Task Estorno_nao_repete_e_exige_motivo()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1013, 200m);
        await db.SaveChangesAsync();

        var (pagamento, _) = await s.Pagamentos.RegistrarAsync(new PedidoDePagamento(
            banco.TenantId, os.Id, PaymentKind.Settlement, PaymentMethod.Pix, 200m), default);

        var (_, semMotivo) = await s.Pagamentos.EstornarAsync(banco.TenantId, pagamento!.Id, " ",
            banco.GerenteId, "Gerente", default);
        Assert.Equal(CodigosDoFinanceiro.Validacao, semMotivo!.Code);

        await s.Pagamentos.EstornarAsync(banco.TenantId, pagamento.Id, "Erro de lançamento.",
            banco.GerenteId, "Gerente", default);

        var (_, repetido) = await s.Pagamentos.EstornarAsync(banco.TenantId, pagamento.Id, "De novo.",
            banco.GerenteId, "Gerente", default);
        Assert.Equal(CodigosDoFinanceiro.OperacaoInvalida, repetido!.Code);
    }

    [Fact]
    public async Task Estorno_nao_avisa_o_cliente_de_pagamento_recebido()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var os = banco.OsPronta(db, 1014, 200m);
        await db.SaveChangesAsync();

        var (pagamento, _) = await s.Pagamentos.RegistrarAsync(new PedidoDePagamento(
            banco.TenantId, os.Id, PaymentKind.Settlement, PaymentMethod.Pix, 200m), default);

        var antes = s.Despachante.Chaves.Count(k => k == FinanceiroEventKeys.PaymentReceived);
        await s.Pagamentos.EstornarAsync(banco.TenantId, pagamento!.Id, "Erro de lançamento.", null, null, default);
        var depois = s.Despachante.Chaves.Count(k => k == FinanceiroEventKeys.PaymentReceived);

        Assert.Equal(antes, depois);
    }

    // ═════════════════════════ Resumo do dia ═════════════════════════

    [Fact]
    public async Task Resumo_do_dia_quebra_por_forma_e_lista_prontas_sem_pagamento()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);

        var paga = banco.OsPronta(db, 2001, 400m);
        var aberta = banco.OsPronta(db, 2002, 900m);
        await db.SaveChangesAsync();

        await s.Pagamentos.RegistrarAsync(new PedidoDePagamento(
            banco.TenantId, paga.Id, PaymentKind.Settlement, PaymentMethod.Pix, 250m), default);
        await s.Pagamentos.RegistrarAsync(new PedidoDePagamento(
            banco.TenantId, paga.Id, PaymentKind.Settlement, PaymentMethod.Credit, 150m, TaxaPercent: 4m), default);

        var hoje = DateOnly.FromDateTime(
            MareAuto.Infrastructure.Services.Common.FusoHorario.AgoraLocal("America/Sao_Paulo"));
        var resumo = await s.Pagamentos.ResumoAsync(banco.TenantId, hoje, default);

        Assert.Equal(400m, resumo.RecebidoBruto);
        Assert.Equal(394m, resumo.RecebidoLiquido);
        Assert.Equal(2, resumo.PorForma.Count);
        Assert.Contains(resumo.PorForma, f => f.Metodo == PaymentMethod.Pix && f.Bruto == 250m);

        // A OS aberta aparece na lista de "cobrar antes de entregar"; a quitada, não.
        Assert.Contains(resumo.ProntasSemPagamento, o => o.OsId == aberta.Id && o.Saldo == 900m);
        Assert.DoesNotContain(resumo.ProntasSemPagamento, o => o.OsId == paga.Id);
    }

    [Fact]
    public async Task Pagamento_de_outra_oficina_nao_entra_na_conta()
    {
        using var banco = new FinanceiroBanco();

        // A OS e o pagamento nascem no tenant de teste.
        using (var db = banco.Novo(banco.GerenteId))
        {
            var s = banco.Montar(db);
            var os = banco.OsPronta(db, 3001, 100m);
            await db.SaveChangesAsync();
            await s.Pagamentos.RegistrarAsync(new PedidoDePagamento(
                banco.TenantId, os.Id, PaymentKind.Settlement, PaymentMethod.Pix, 100m), default);
        }

        // O filtro global de tenant (fundação) é o que impede a outra oficina de ver o dinheiro.
        using var outro = banco.NovoSemTenant();
        var doOutro = await outro.Payments.IgnoreQueryFilters()
            .CountAsync(p => p.TenantId == banco.OutroTenantId);
        Assert.Equal(0, doOutro);
    }
}
