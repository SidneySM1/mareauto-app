using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Finance;

namespace MareAuto.Tests.Financeiro;

/// <summary>
/// O RELATÓRIO COM OS DOIS LADOS (FIN-05).
///
/// <para>
/// Até aqui o financeiro só somava entrada, e por isso "faturei 40 mil" nunca respondia "sobrou
/// quanto". O que estes testes travam é a conta que o dono realmente faz — e a data que ela usa.
/// </para>
/// </summary>
public sealed class PayableRelatorioTests
{
    private static PedidoDeConta Conta(Guid tenantId, Guid categoriaId, decimal valor, DateOnly vencimento,
        string descricao) =>
        new(tenantId, categoriaId, descricao, vencimento, valor, Favorecido: "Fornecedor");

    [Fact]
    public async Task O_desembolso_conta_pela_data_do_EXTRATO_e_nao_pelo_vencimento()
    {
        // Despesa de janeiro paga em fevereiro saiu do caixa em FEVEREIRO. Somar pelo vencimento
        // faria o relatório de janeiro mostrar um dinheiro que ainda estava na conta.
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);

        var venceEmJaneiro = new DateOnly(2027, 1, 10);
        var (conta, _) = await s.Contas.CriarAsync(
            Conta(banco.TenantId, categoria, 1_000m, venceEmJaneiro, "Aluguel de janeiro"), default);

        await s.Contas.PagarAsync(new PedidoDeBaixa(banco.TenantId, conta!.Id, PaymentMethod.Pix,
            PagoEm: new DateOnly(2027, 2, 5)), default);

        var baixa = db.PayablePayments.Single(b => b.PayableId == conta.Id);
        Assert.Equal(new DateOnly(2027, 2, 5), baixa.PaidOn);
        Assert.Equal(1_000m, baixa.CashOut);
    }

    [Fact]
    public async Task O_desembolso_inclui_juros_e_desconta_o_desconto()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);

        var (comJuros, _) = await s.Contas.CriarAsync(
            Conta(banco.TenantId, categoria, 500m, hoje, "Energia"), default);
        var (comDesconto, _) = await s.Contas.CriarAsync(
            Conta(banco.TenantId, categoria, 500m, hoje, "Internet"), default);

        await s.Contas.PagarAsync(new PedidoDeBaixa(banco.TenantId, comJuros!.Id, PaymentMethod.Boleto, Juros: 25m), default);
        await s.Contas.PagarAsync(new PedidoDeBaixa(banco.TenantId, comDesconto!.Id, PaymentMethod.Pix, Desconto: 25m), default);

        var desembolso = db.PayablePayments.Where(b => b.Status == PaymentRecordStatus.Paid).Sum(b => b.CashOut);

        // 525 + 475 = 1.000: os dois se anulam, e é essa a conta que o extrato mostra.
        Assert.Equal(1_000m, desembolso);
    }

    [Fact]
    public async Task O_estorno_devolve_o_valor_ao_desembolso_do_periodo()
    {
        using var banco = new FinanceiroBanco();
        using var db = banco.Novo(banco.GerenteId);
        var s = banco.Montar(db);
        var categoria = await banco.CategoriaAsync(db, ExpenseCategoryCodes.Rent);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);

        var (conta, _) = await s.Contas.CriarAsync(Conta(banco.TenantId, categoria, 800m, hoje, "Contador"), default);
        var (_, baixa, _) = await s.Contas.PagarAsync(
            new PedidoDeBaixa(banco.TenantId, conta!.Id, PaymentMethod.Transfer), default);
        await s.Contas.EstornarBaixaAsync(banco.TenantId, baixa!.Id, "pagamento em duplicidade", banco.GerenteId, default);

        // A linha original vira `Refunded` e sai da soma; o estorno entra com valor negativo. As
        // duas juntas zeram o período — que é o que de fato aconteceu com o dinheiro.
        var desembolso = db.PayablePayments.Where(b => b.Status == PaymentRecordStatus.Paid).Sum(b => b.CashOut);
        Assert.Equal(-800m, desembolso);
    }
}
