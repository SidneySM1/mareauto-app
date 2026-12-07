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
}
