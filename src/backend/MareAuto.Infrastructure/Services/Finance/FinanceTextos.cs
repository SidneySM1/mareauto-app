using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Finance;

/// <summary>
/// Rótulos pt-BR do financeiro que a INFRASTRUCTURE também precisa: o texto da forma de pagamento
/// entra na mensagem de WhatsApp (<c>payment.received</c> → "via PIX"), e mensagem é montada aqui,
/// não no endpoint.
///
/// <c>MareAuto.API.Common.Rotulos.Financeiro.cs</c> DELEGA para esta classe em vez de repetir o
/// <c>switch</c> — assim "Cartão de crédito" é uma string só no backend. O espelho do front está em
/// <c>src/lib/labels/financeiro.ts</c>.
/// </summary>
public static class FinanceTextos
{
    public static string Forma(PaymentMethod metodo) => metodo switch
    {
        PaymentMethod.Pix => "PIX",
        PaymentMethod.Cash => "Dinheiro",
        PaymentMethod.Debit => "Cartão de débito",
        PaymentMethod.Credit => "Cartão de crédito",
        PaymentMethod.Transfer => "Transferência",
        PaymentMethod.Boleto => "Boleto",
        PaymentMethod.Check => "Cheque",
        PaymentMethod.Other => "Outra forma",
        _ => metodo.ToString(),
    };

    /// <summary>"Sem intermediário", "Asaas", "Stripe" — quem gera o PIX da oficina.</summary>
    public static string ProvedorDePix(PaymentProvider provedor) => provedor switch
    {
        PaymentProvider.Static => "Sem intermediário",
        PaymentProvider.Asaas => "Asaas",
        PaymentProvider.Stripe => "Stripe",
        _ => provedor.ToString(),
    };

    /// <summary>Situação da COBRANÇA emitida (não confundir com a do recebimento).</summary>
    public static string SituacaoDaCobranca(PaymentChargeStatus status) => status switch
    {
        PaymentChargeStatus.Pending => "Esperando pagamento",
        PaymentChargeStatus.Paid => "Pago",
        PaymentChargeStatus.Expired => "QR vencido",
        PaymentChargeStatus.Cancelled => "Cancelada",
        PaymentChargeStatus.Failed => "Recusada",
        _ => status.ToString(),
    };

    /// <summary>"Sinal", "Pagamento", "Estorno" — como a linha aparece na lista e no recibo.</summary>
    public static string Natureza(PaymentKind tipo) => tipo switch
    {
        PaymentKind.Advance => "Sinal",
        PaymentKind.Settlement => "Pagamento",
        PaymentKind.Refund => "Estorno",
        _ => tipo.ToString(),
    };

    public static string SituacaoDoPagamento(PaymentRecordStatus status) => status switch
    {
        PaymentRecordStatus.Paid => "Recebido",
        PaymentRecordStatus.Refunded => "Estornado",
        PaymentRecordStatus.Cancelled => "Cancelado",
        _ => status.ToString(),
    };

    public static string SituacaoDaParcela(ReceivableStatus status) => status switch
    {
        ReceivableStatus.Pending => "Em aberto",
        ReceivableStatus.Paid => "Quitada",
        ReceivableStatus.Overdue => "Vencida",
        ReceivableStatus.Cancelled => "Cancelada",
        _ => status.ToString(),
    };

    public static string SituacaoDaComissao(CommissionStatus status) => status switch
    {
        CommissionStatus.Pending => "Pendente",
        CommissionStatus.Approved => "Aprovada",
        CommissionStatus.Paid => "Paga",
        _ => status.ToString(),
    };

    /// <summary>"dezembro de 2026" a partir de <c>AAAA-MM</c>; devolve o próprio texto se não for período.</summary>
    public static string Periodo(string? periodo)
    {
        if (!Domain.Entities.Commission.PeriodoValido(periodo)) return periodo ?? string.Empty;
        var ano = int.Parse(periodo![..4], System.Globalization.CultureInfo.InvariantCulture);
        var mes = int.Parse(periodo[5..], System.Globalization.CultureInfo.InvariantCulture);
        return $"{Meses[mes - 1]} de {ano}";
    }

    private static readonly string[] Meses =
    [
        "janeiro", "fevereiro", "março", "abril", "maio", "junho",
        "julho", "agosto", "setembro", "outubro", "novembro", "dezembro",
    ];

    // ── Contas a pagar (FIN-05) ─────────────────────────────────────────────────────────────

    /// <summary>"Em aberto", "Paga", "Vencida", "Cancelada".</summary>
    public static string SituacaoDaConta(PayableStatus status) => status switch
    {
        PayableStatus.Pending => "Em aberto",
        PayableStatus.Paid => "Paga",
        PayableStatus.Overdue => "Vencida",
        PayableStatus.Cancelled => "Cancelada",
        _ => status.ToString(),
    };

    /// <summary>
    /// De onde a conta veio. "Lançada na mão" e não "Manual" porque é o que a pessoa diria — e
    /// porque o contraste com "Lançada pelo sistema" é o que explica a conta que ninguém digitou.
    /// </summary>
    public static string OrigemDaConta(PayableOrigin origem) => origem switch
    {
        PayableOrigin.Manual => "Lançada na mão",
        PayableOrigin.Recurrence => "Conta fixa",
        PayableOrigin.PurchaseOrder => "Pedido de compra",
        PayableOrigin.Commission => "Comissão da equipe",
        PayableOrigin.Payroll => "Salário",
        _ => origem.ToString(),
    };

    /// <summary>"Uma vez", "Toda semana", "Todo mês"… — como a tela pergunta, sem a palavra "recorrência".</summary>
    public static string Periodicidade(RecurrenceFrequency frequencia, int intervalo = 1)
    {
        if (intervalo > 1)
        {
            var unidade = frequencia switch
            {
                RecurrenceFrequency.Weekly => "semanas",
                RecurrenceFrequency.Biweekly => "quinzenas",
                RecurrenceFrequency.Monthly => "meses",
                RecurrenceFrequency.Quarterly => "trimestres",
                RecurrenceFrequency.Semiannual => "semestres",
                _ => "anos",
            };
            return $"A cada {intervalo} {unidade}";
        }

        return frequencia switch
        {
            RecurrenceFrequency.Weekly => "Toda semana",
            RecurrenceFrequency.Biweekly => "A cada 15 dias",
            RecurrenceFrequency.Monthly => "Todo mês",
            RecurrenceFrequency.Quarterly => "A cada 3 meses",
            RecurrenceFrequency.Semiannual => "A cada 6 meses",
            RecurrenceFrequency.Annual => "Todo ano",
            _ => frequencia.ToString(),
        };
    }

    /// <summary>
    /// O que fazer quando cai no fim de semana. Diz "sábado ou domingo" e nunca "dia útil": sem
    /// calendário de feriados, prometer dia útil e cair no padroeiro da cidade seria pior que não
    /// prometer nada.
    /// </summary>
    public static string RegraDeFimDeSemana(DueDateAdjustment regra) => regra switch
    {
        DueDateAdjustment.KeepDay => "Mantém a data",
        DueDateAdjustment.PreviousBusinessDay => "Antecipa para a sexta",
        DueDateAdjustment.NextBusinessDay => "Adia para a segunda",
        _ => regra.ToString(),
    };

    /// <summary>"Ativa", "Pausada", "Encerrada".</summary>
    public static string SituacaoDaContaFixa(PayableScheduleStatus status) => status switch
    {
        PayableScheduleStatus.Active => "Ativa",
        PayableScheduleStatus.Paused => "Pausada",
        PayableScheduleStatus.Ended => "Encerrada",
        _ => status.ToString(),
    };

    /// <summary>"Fixa", "Variável", "Pessoal", "Impostos" — como o relatório agrupa.</summary>
    public static string NaturezaDaDespesa(ExpenseCategoryKind tipo) => tipo switch
    {
        ExpenseCategoryKind.Fixed => "Fixa",
        ExpenseCategoryKind.Variable => "Variável",
        ExpenseCategoryKind.People => "Pessoal",
        ExpenseCategoryKind.Taxes => "Impostos",
        _ => tipo.ToString(),
    };

    /// <summary>
    /// A regra inteira numa frase, do jeito que a lista de contas fixas mostra:
    /// "Todo mês, dia 5. Sábado ou domingo antecipa para a sexta."
    /// </summary>
    public static string ResumoDaContaFixa(RecurrenceFrequency frequencia, int intervalo, int diaDoMes,
        bool ultimoDiaDoMes, DueDateAdjustment regraFimDeSemana)
    {
        var quando = Periodicidade(frequencia, intervalo);
        var dia = frequencia is RecurrenceFrequency.Weekly or RecurrenceFrequency.Biweekly
            ? string.Empty
            : ultimoDiaDoMes ? ", no último dia" : $", dia {diaDoMes}";

        var fds = regraFimDeSemana switch
        {
            DueDateAdjustment.PreviousBusinessDay => " Sábado ou domingo antecipa para a sexta.",
            DueDateAdjustment.NextBusinessDay => " Sábado ou domingo adia para a segunda.",
            _ => string.Empty,
        };

        return $"{quando}{dia}.{fds}";
    }
}
