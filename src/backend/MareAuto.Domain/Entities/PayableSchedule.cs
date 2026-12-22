using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// A CONTA FIXA: a regra que fabrica contas a pagar. Aluguel, contador, internet, salário.
///
/// <para>
/// É entidade própria, e não um campo em <see cref="Payable"/>, por três motivos concretos:
/// os ciclos de vida são diferentes (a conta tem vencimento e saldo; a regra tem âncora e "até
/// onde já gerei"); o índice do painel — <c>(tenant, status, vencimento)</c> — perderia
/// seletividade se tivesse de filtrar modelos; e editar a regra sem reescrever o passado só é
/// possível se ela tiver identidade.
/// </para>
///
/// <para>
/// O precedente do acordo de "pagar depois" NÃO serve aqui: lá as parcelas nascem todas de uma vez
/// e a regra morre no serviço, porque um acordo é finito. Aluguel não é — precisa de
/// <see cref="NextDueDate"/> e <see cref="GeneratedCount"/> em disco para gerar adiantado sem
/// duplicar depois de um reinício, já que o agendador guarda a última execução em MEMÓRIA.
/// </para>
/// </summary>
public class PayableSchedule : TenantEntity
{
    public string Description { get; set; } = string.Empty;

    public Guid? SupplierId { get; set; }
    public string? PayeeName { get; set; }

    public Guid ExpenseCategoryId { get; set; }

    public decimal Amount { get; set; }

    public RecurrenceFrequency Frequency { get; set; } = RecurrenceFrequency.Monthly;

    /// <summary>"A cada N" (teto <see cref="CalendarioDeRecorrencia.MaxIntervalo"/>).</summary>
    public int Interval { get; set; } = 1;

    /// <summary>
    /// A ÂNCORA, e ela não muda. Toda data da série é derivada daqui por índice; é o que impede a
    /// conta do dia 31 de escorregar para 28 e nunca mais voltar.
    /// </summary>
    public DateOnly StartDate { get; set; }

    /// <summary>
    /// O dia pretendido, 1–31. Separado da âncora porque é MUTÁVEL: "mudou o aluguel para o dia 5"
    /// não pode exigir recriar a regra nem reescrever o que já passou.
    /// </summary>
    public int DayOfMonth { get; set; } = 1;

    /// <summary>"Todo último dia do mês" — diferente de dia 31, e quem escolhe quer a diferença.</summary>
    public bool UseLastDayOfMonth { get; set; }

    public DueDateAdjustment WeekendRule { get; set; } = DueDateAdjustment.KeepDay;

    /// <summary>Último vencimento permitido; nulo = sem fim.</summary>
    public DateOnly? EndDate { get; set; }

    /// <summary>Quantas ocorrências ao todo; nulo = sem fim. Vira <c>Payable.OccurrenceCount</c>.</summary>
    public int? MaxOccurrences { get; set; }

    /// <summary>
    /// Quantas já foram geradas. É daqui que sai o próximo <c>OccurrenceNumber</c>, e por isso
    /// NUNCA decrementa: número de ocorrência não se reaproveita, nem quando uma é cancelada por
    /// edição da regra. Se reaproveitasse, o índice único que impede duplicata seria furado.
    /// </summary>
    public int GeneratedCount { get; set; }

    /// <summary>A próxima a gerar. Nulo quando a regra se encerrou.</summary>
    public DateOnly? NextDueDate { get; set; }

    /// <summary>
    /// Quantos dias à frente o motor gera. 45 cobre "o boleto chega 30 dias antes" e deixa o mês
    /// seguinte visível enquanto o atual está aberto, sem encher a tabela com um ano de futuro que
    /// toda edição de regra teria de consertar.
    /// </summary>
    public int LeadDays { get; set; } = 45;

    public PayableScheduleStatus Status { get; set; } = PayableScheduleStatus.Active;

    /// <summary>
    /// A IDEMPOTÊNCIA das regras que nascem de um fato do sistema — hoje só
    /// <c>payroll|{usuarioId}</c>, o salário gerado da ficha da pessoa.
    ///
    /// <para>
    /// Com índice único filtrado por tenant, como em <c>Payable.SourceKey</c>. Sem ele, dois
    /// cliques no botão "Gerar conta fixa do salário" criariam duas regras, e a partir do mês
    /// seguinte o mesmo salário sairia duas vezes — calado, porque ninguém confere duas linhas
    /// iguais numa lista que deveria ter uma.
    /// </para>
    /// </summary>
    public string? SourceKey { get; set; }

    public DateTime? PausedAt { get; set; }
    public string? PauseReason { get; set; }
    public DateTime? EndedAt { get; set; }
    public Guid? CreatedById { get; set; }

    /// <summary>Em atividade e ainda com data para gerar.</summary>
    public bool PodeGerar => Status == PayableScheduleStatus.Active && NextDueDate is not null;

    /// <summary>
    /// A n-ésima data da série (0-based), com o ajuste de fim de semana. Delega para
    /// <see cref="CalendarioDeRecorrencia"/> — a aritmética mora lá para ser testada sem banco.
    /// </summary>
    public DateOnly DataDaOcorrencia(int indice) => CalendarioDeRecorrencia.DataDaOcorrencia(
        StartDate, Frequency, Interval, indice, DayOfMonth, UseLastDayOfMonth, WeekendRule);

    /// <summary>
    /// A próxima data estritamente depois de <paramref name="depoisDe"/>, ou a primeira quando
    /// nulo. Nulo também quando a série já passou de <see cref="EndDate"/>.
    ///
    /// <para>
    /// Varre do índice ZERO, e isso é deliberado: a busca de DATA não pode depender de
    /// <see cref="GeneratedCount"/>, que é contagem de NUMERAÇÃO. Misturar as duas quebrava o caso
    /// de editar o dia do vencimento — a regeneração começava no índice já gerado e pulava meses,
    /// deixando a conta fixa sem nenhuma ocorrência nova. Varrer do zero é barato (aritmética de
    /// data pura) e não tem como errar.
    /// </para>
    ///
    /// <para>
    /// O teto de <see cref="MaxOccurrences"/> NÃO é conferido aqui: quem confere é o serviço, que
    /// sabe contar só as ocorrências VIVAS. Se fosse por <see cref="GeneratedCount"/>, uma edição
    /// de calendário que cancela e regera encurtaria o carnê de 12 para 10 sem ninguém pedir.
    /// </para>
    /// </summary>
    public DateOnly? ProximaData(DateOnly? depoisDe)
    {
        for (var i = 0; i < 4000; i++)
        {
            var data = DataDaOcorrencia(i);
            if (EndDate is { } fim && data > fim) return null;
            if (depoisDe is null || data > depoisDe) return data;
        }
        return null;
    }
}
