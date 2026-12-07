using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Finance;

namespace MareAuto.API.Common;

/// <summary>
/// Rótulos pt-BR do módulo financeiro (DOMINIO §7), espelhados em <c>src/lib/labels/financeiro.ts</c>.
/// Partial de <c>Rotulos</c> — o arquivo base é da fundação.
///
/// DELEGA para <c>MareAuto.Infrastructure.Services.Finance.FinanceTextos</c> em vez de repetir os
/// <c>switch</c>: a mensagem de WhatsApp ("Recebemos R$ 300 via PIX") é montada na Infrastructure, que
/// não referencia este projeto, então o texto precisa viver lá. Repetir aqui daria duas verdades para
/// a mesma palavra — e a do recibo é a que o cliente lê.
///
/// <c>SituacaoDePagamento</c> (o <c>PaymentStatus</c> da OS) NÃO está aqui: já existe em
/// <c>Rotulos.Os.cs</c>, do módulo <c>os</c>, que é quem expõe o campo no detalhe.
/// </summary>
public static partial class Rotulos
{
    /// <summary>"PIX", "Dinheiro", "Cartão de crédito"…</summary>
    public static string FormaDePagamento(PaymentMethod metodo) => FinanceTextos.Forma(metodo);

    /// <summary>"Sem intermediário", "Asaas", "Stripe".</summary>
    public static string ProvedorDePix(PaymentProvider provedor) => FinanceTextos.ProvedorDePix(provedor);

    /// <summary>"Esperando pagamento", "Pago", "QR vencido", "Cancelada", "Recusada".</summary>
    public static string SituacaoDaCobranca(PaymentChargeStatus status) => FinanceTextos.SituacaoDaCobranca(status);

    /// <summary>"Sinal", "Pagamento", "Estorno" — a natureza da linha no extrato da OS.</summary>
    public static string NaturezaDoPagamento(PaymentKind tipo) => FinanceTextos.Natureza(tipo);

    /// <summary>"Recebido", "Estornado", "Cancelado" — situação da LINHA de pagamento.</summary>
    public static string SituacaoDoPagamento(PaymentRecordStatus status) => FinanceTextos.SituacaoDoPagamento(status);

    /// <summary>"Em aberto", "Quitada", "Vencida", "Cancelada".</summary>
    public static string SituacaoDaParcela(ReceivableStatus status) => FinanceTextos.SituacaoDaParcela(status);

    /// <summary>"Pendente", "Aprovada", "Paga".</summary>
    public static string SituacaoDaComissao(CommissionStatus status) => FinanceTextos.SituacaoDaComissao(status);

    /// <summary>"dezembro de 2026" a partir de <c>AAAA-MM</c>.</summary>
    public static string PeriodoDeComissao(string? periodo) => FinanceTextos.Periodo(periodo);

    /// <summary>
    /// Vencimento em texto de balcão: "vence em 9 dias", "vence hoje", "venceu há 3 dias". Recebe
    /// DIAS DE ATRASO (positivo = atrasado), que é o que a parcela sabe calcular.
    /// </summary>
    public static string VencimentoDaParcela(int diasDeAtraso) => diasDeAtraso switch
    {
        0 => "vence hoje",
        -1 => "vence amanhã",
        < -1 => $"vence em {-diasDeAtraso} dias",
        1 => "venceu ontem",
        _ => $"venceu há {diasDeAtraso} dias",
    };
}
