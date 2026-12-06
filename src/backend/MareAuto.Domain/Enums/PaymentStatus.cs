namespace MareAuto.Domain.Enums;

/// <summary>
/// Situação de pagamento DERIVADA da OS (DOMINIO §7; RN-26). Quem recalcula é o módulo
/// <c>financeiro</c> a cada pagamento; sem o módulo ligado a OS fica em
/// <see cref="NotApplicable"/> e a entrega só mostra o toggle informativo.
/// </summary>
public enum PaymentStatus
{
    /// <summary>Tem saldo e nada foi pago.</summary>
    Pending,
    /// <summary>Pago em parte.</summary>
    Partial,
    /// <summary>Quitado.</summary>
    Paid,
    /// <summary>Entregue com "pagar depois" autorizado (gera <c>Receivable</c>).</summary>
    Later,
    /// <summary>Módulo Financeiro desligado.</summary>
    NotApplicable,
}
