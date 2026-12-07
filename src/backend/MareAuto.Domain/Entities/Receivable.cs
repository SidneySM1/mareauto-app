using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Parcela a receber (DOMINIO §2.17; FIN-02/FIN-03). Nasce de "Pagar depois" na entrega: sem o
/// Financeiro ligado a entrega nem olha para isto, e com ele ligado a entrega só sai quitada ou com
/// estas parcelas AUTORIZADAS por Gerente, Dono ou Financeiro (RN-26) — o
/// <see cref="AuthorizedById"/> existe para que "quem liberou o carro sem receber" tenha nome.
///
/// Vínculos para fora do módulo são Guid solto (PLANO §3): <see cref="ServiceOrderId"/>,
/// <see cref="CustomerId"/>, <see cref="AuthorizedById"/>.
/// </summary>
public class Receivable : TenantEntity
{
    public Guid ServiceOrderId { get; set; }
    public Guid CustomerId { get; set; }

    /// <summary>1-based dentro do acordo ("2 de 3").</summary>
    public int InstallmentNumber { get; set; } = 1;

    /// <summary>Quantas parcelas o acordo tem no total.</summary>
    public int InstallmentCount { get; set; } = 1;

    /// <summary><c>DateOnly</c>: vencimento é dia, não instante — não sofre fuso.</summary>
    public DateOnly DueDate { get; set; }

    public decimal Amount { get; set; }

    /// <summary>Quanto já entrou nesta parcela (permite quitação parcial).</summary>
    public decimal PaidAmount { get; set; }

    public ReceivableStatus Status { get; set; } = ReceivableStatus.Pending;

    /// <summary>Quem autorizou o "pagar depois" (G/O/F — RN-26).</summary>
    public Guid? AuthorizedById { get; set; }

    public DateTime? PaidAt { get; set; }

    /// <summary>Avisos de cobrança já enviados (máx. 2 — FIN-03): a guarda do job contra insistir.</summary>
    public int RemindersSent { get; set; }

    /// <summary>Último aviso enviado — evita dois avisos no mesmo dia se o job rodar duas vezes.</summary>
    public DateTime? LastReminderAt { get; set; }

    public string? Notes { get; set; }

    /// <summary>Saldo da parcela. Nunca negativo.</summary>
    public decimal Saldo => Math.Max(0m, Amount - PaidAmount);

    /// <summary>Em aberto: nem quitada nem cancelada (<c>Pending</c> ou <c>Overdue</c>).</summary>
    public bool EstaAberta => Status is ReceivableStatus.Pending or ReceivableStatus.Overdue;

    /// <summary>"2 de 3" — como a lista e a mensagem ao cliente mostram.</summary>
    public string Rotulo => InstallmentCount > 1 ? $"{InstallmentNumber} de {InstallmentCount}" : "única";

    /// <summary>Dias de atraso em relação a <paramref name="hoje"/>; 0 ou negativo quando ainda não venceu.</summary>
    public int DiasDeAtraso(DateOnly hoje) => hoje.DayNumber - DueDate.DayNumber;

    /// <summary>
    /// Deriva <see cref="Status"/> de <see cref="PaidAmount"/> e do vencimento. Chamar sempre depois
    /// de mexer no valor pago: é o único lugar que decide Pending/Paid/Overdue, então a tela, o job e
    /// a quitação nunca discordam. Parcela <c>Cancelled</c> não volta sozinha.
    /// </summary>
    public ReceivableStatus RecalcularStatus(DateOnly hoje)
    {
        if (Status == ReceivableStatus.Cancelled) return Status;

        if (Saldo <= 0m)
        {
            Status = ReceivableStatus.Paid;
            PaidAt ??= DateTime.UtcNow;
            return Status;
        }

        PaidAt = null;
        Status = DueDate < hoje ? ReceivableStatus.Overdue : ReceivableStatus.Pending;
        return Status;
    }
}
