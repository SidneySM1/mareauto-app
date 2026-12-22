using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Conta a pagar (FIN-05). O espelho de <see cref="Receivable"/> do outro lado do caixa: até hoje o
/// sistema só sabia dizer "quanto entrou e quem me deve", e o dono não conseguia responder "quanto
/// saiu e a quem eu devo" — nem o aluguel, nem o salário, nem a fatura do fornecedor.
///
/// <para>
/// Onde deu, isto é CÓPIA do <see cref="Receivable"/> de propósito: <c>DateOnly</c> no vencimento,
/// <c>Saldo</c>, <c>Rotulo</c> e um <see cref="RecalcularStatus"/> como único lugar que decide a
/// situação. Quem já leu um dos dois arquivos não precisa reaprender nada no outro.
/// </para>
///
/// <para>
/// Vínculos para FORA do módulo são Guid solto (PLANO §3): <see cref="SupplierId"/>,
/// <see cref="ApprovedById"/>, <see cref="SourceId"/>. Para DENTRO do módulo há chave estrangeira
/// de verdade: <see cref="ExpenseCategoryId"/> e <see cref="PayableScheduleId"/>.
/// </para>
/// </summary>
public class Payable : TenantEntity
{
    /// <summary>Número por oficina (sequência <c>"AP"</c>), que é como a conta é citada: "conta #37".</summary>
    public int Number { get; set; }

    /// <summary>Fornecedor do catálogo, quando a conta é de quem já está cadastrado. Guid solto.</summary>
    public Guid? SupplierId { get; set; }

    /// <summary>
    /// Para quem se paga, em texto, quando não há fornecedor cadastrado — "Enel", "contador",
    /// "Imobiliária Centro". Exigir cadastro para lançar a conta de luz é a fricção que faz a tela
    /// ser abandonada.
    /// </summary>
    public string? PayeeName { get; set; }

    public Guid ExpenseCategoryId { get; set; }

    public string Description { get; set; } = string.Empty;

    /// <summary><c>DateOnly</c>: vencimento é dia, não instante — não sofre fuso.</summary>
    public DateOnly DueDate { get; set; }

    /// <summary>Emissão da nota ou do boleto. Dia, pelo mesmo motivo do vencimento.</summary>
    public DateOnly? IssueDate { get; set; }

    /// <summary>
    /// Mês de competência <c>AAAA-MM</c>, no formato de <c>Commission.Period</c>: a despesa de
    /// janeiro paga em fevereiro continua sendo de janeiro no relatório.
    /// </summary>
    public string? Competence { get; set; }

    /// <summary>O combinado. Juros e desconto NÃO entram aqui — ficam na baixa.</summary>
    public decimal Amount { get; set; }

    /// <summary>Quanto do PRINCIPAL já foi abatido (permite pagamento parcial).</summary>
    public decimal PaidAmount { get; set; }

    public PayableStatus Status { get; set; } = PayableStatus.Pending;

    public PayableOrigin Origin { get; set; } = PayableOrigin.Manual;

    /// <summary>A conta fixa que gerou esta ocorrência. FK de verdade: é do próprio módulo.</summary>
    public Guid? PayableScheduleId { get; set; }

    /// <summary>1-based dentro da regra. Com <see cref="OccurrenceCount"/>, vira "3 de 12".</summary>
    public int? OccurrenceNumber { get; set; }

    /// <summary>Quantas ocorrências a regra tem no total; nulo quando ela não tem fim.</summary>
    public int? OccurrenceCount { get; set; }

    /// <summary>
    /// A IDEMPOTÊNCIA das contas automáticas, com índice único filtrado por tenant:
    /// <c>purchase_order|{id}</c>, <c>commission|{periodo}|{usuarioId}</c>. Sem isto, conferir o
    /// mesmo pedido em duas abas criaria duas dívidas iguais.
    /// </summary>
    public string? SourceKey { get; set; }

    /// <summary>Id da origem (pedido de compra, por exemplo). Guid solto: é de outro módulo.</summary>
    public Guid? SourceId { get; set; }

    public DateTime? PaidAt { get; set; }

    /// <summary>Quem liberou o pagamento. O espelho de <c>Receivable.AuthorizedById</c>: gastar tem nome.</summary>
    public Guid? ApprovedById { get; set; }

    public DateTime? ApprovedAt { get; set; }

    /// <summary>Avisos de vencimento já enviados (máx. 2): a guarda do job contra insistir.</summary>
    public int RemindersSent { get; set; }

    /// <summary>Último aviso — impede dois no mesmo dia se o job rodar de novo.</summary>
    public DateTime? LastReminderAt { get; set; }

    /// <summary>Boleto ou nota: chave do <c>IFileStorage</c>, convenção de <c>Payment.ReceiptFileKey</c>.</summary>
    public string? DocumentFileKey { get; set; }

    /// <summary>
    /// Linha digitável do boleto. Guardar o texto resolve 90% do uso real — copiar e colar no
    /// aplicativo do banco — sem precisar de leitura de código de barras por câmera.
    /// </summary>
    public string? BarcodeLine { get; set; }

    public string? Notes { get; set; }

    /// <summary>Quanto ainda falta do principal. Nunca negativo.</summary>
    public decimal Saldo => Math.Max(0m, Amount - PaidAmount);

    /// <summary>Em aberto: nem paga nem cancelada.</summary>
    public bool EstaAberta => Status is PayableStatus.Pending or PayableStatus.Overdue;

    /// <summary>"3 de 12" quando a regra tem fim; "recorrente" quando não tem; "única" nas avulsas.</summary>
    public string Rotulo => OccurrenceCount > 1 && OccurrenceNumber is not null
        ? $"{OccurrenceNumber} de {OccurrenceCount}"
        : PayableScheduleId is not null ? "recorrente" : "única";

    /// <summary>Dias de atraso; 0 ou negativo quando ainda não venceu.</summary>
    public int DiasDeAtraso(DateOnly hoje) => hoje.DayNumber - DueDate.DayNumber;

    /// <summary>
    /// Deriva <see cref="Status"/> do valor pago e do vencimento. Chamar sempre depois de mexer em
    /// <see cref="PaidAmount"/>: é o ÚNICO lugar que decide Pending/Paid/Overdue, então painel, job
    /// e baixa nunca discordam. Conta <c>Cancelled</c> não volta sozinha.
    ///
    /// <para>Cópia fiel de <see cref="Receivable.RecalcularStatus"/> — se um mudar, o outro muda junto.</para>
    /// </summary>
    public PayableStatus RecalcularStatus(DateOnly hoje)
    {
        if (Status == PayableStatus.Cancelled) return Status;

        if (Saldo <= 0m)
        {
            Status = PayableStatus.Paid;
            PaidAt ??= DateTime.UtcNow;
            return Status;
        }

        PaidAt = null;
        Status = DueDate < hoje ? PayableStatus.Overdue : PayableStatus.Pending;
        return Status;
    }
}
