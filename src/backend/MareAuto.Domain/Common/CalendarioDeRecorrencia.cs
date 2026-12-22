using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Common;

/// <summary>
/// A ARITMÉTICA DAS CONTAS FIXAS. Pura e sem banco, para que o caso difícil tenha teste barato.
///
/// <para>
/// <b>A regra que sustenta tudo: a n-ésima data sai da ÂNCORA, nunca da anterior.</b> Encadear
/// (pegar a última data gerada e somar um mês) produz 31/01 → 28/02 → <b>28/03</b>, e o aluguel do
/// dia 31 anda para trás para sempre. O defeito é silencioso — só aparece em março, três meses
/// depois de alguém cadastrar a conta — e é por isso que <see cref="DataDaOcorrencia"/> recebe o
/// índice <c>n</c> em vez de uma data anterior: assim não existe a possibilidade de encadear.
/// </para>
///
/// <para>
/// É o mesmo princípio que <c>dividirEmParcelas</c> já usa no front para o carnê, e vale a pena
/// dizer em voz alta: <c>AddMonths</c> do .NET já trunca 31/jan para 28/fev, então o truncamento
/// sozinho não é o problema. O problema é usar o resultado truncado como ponto de partida seguinte.
/// </para>
/// </summary>
public static class CalendarioDeRecorrencia
{
    /// <summary>Teto de "a cada N": acima disso é erro de digitação, não intenção.</summary>
    public const int MaxIntervalo = 12;

    /// <summary>
    /// A n-ésima ocorrência (<paramref name="n"/> 0-based a partir de <paramref name="ancora"/>),
    /// JÁ com o ajuste de fim de semana aplicado.
    /// </summary>
    /// <param name="ancora">A data de início da regra. Imutável: é dela que toda data é derivada.</param>
    /// <param name="diaDoMes">
    /// O dia pretendido (1–31), separado da âncora porque "mudou o aluguel para o dia 5" não pode
    /// exigir reescrever o histórico. Ignorado nas frequências por semana.
    /// </param>
    /// <param name="ultimoDiaDoMes">
    /// "Todo último dia do mês", que NÃO é a mesma coisa que dia 31: em fevereiro o último dia é 28
    /// e em abril é 30, e quem escolhe isto quer exatamente isso, não um dia 31 que escorrega.
    /// </param>
    public static DateOnly DataDaOcorrencia(
        DateOnly ancora,
        RecurrenceFrequency frequencia,
        int intervalo,
        int n,
        int diaDoMes,
        bool ultimoDiaDoMes,
        DueDateAdjustment ajuste)
    {
        var bruta = SemAjuste(ancora, frequencia, intervalo, n, diaDoMes, ultimoDiaDoMes);
        return AjustarFimDeSemana(bruta, ajuste);
    }

    /// <summary>
    /// A n-ésima ocorrência SEM o ajuste de fim de semana. É esta data que serve de referência para
    /// a seguinte — o deslocamento é da ocorrência, nunca da série.
    /// </summary>
    public static DateOnly SemAjuste(
        DateOnly ancora,
        RecurrenceFrequency frequencia,
        int intervalo,
        int n,
        int diaDoMes,
        bool ultimoDiaDoMes)
    {
        if (n < 0) throw new ArgumentOutOfRangeException(nameof(n));
        var passo = Math.Clamp(intervalo <= 0 ? 1 : intervalo, 1, MaxIntervalo);

        if (frequencia is RecurrenceFrequency.Weekly or RecurrenceFrequency.Biweekly)
        {
            // Semana é contagem de dias: não há "dia do mês" para escorregar, e somar 7 ou 14 dias
            // a partir da âncora atravessa mês e ano sem caso especial.
            var dias = (frequencia == RecurrenceFrequency.Weekly ? 7 : 14) * passo * n;
            return ancora.AddDays(dias);
        }

        var meses = MesesPorCiclo(frequencia) * passo * n;
        var noMes = ancora.AddMonths(meses);
        var ultimo = DateTime.DaysInMonth(noMes.Year, noMes.Month);
        var dia = ultimoDiaDoMes ? ultimo : Math.Clamp(diaDoMes, 1, ultimo);
        return new DateOnly(noMes.Year, noMes.Month, dia);
    }

    /// <summary>
    /// Desloca sábado e domingo conforme a regra. Nunca fala em "dia útil": não há calendário de
    /// feriados, e prometer o que não se cumpre é pior que não prometer.
    /// </summary>
    public static DateOnly AjustarFimDeSemana(DateOnly data, DueDateAdjustment ajuste)
    {
        if (ajuste == DueDateAdjustment.KeepDay) return data;
        if (!CaiNoFimDeSemana(data)) return data;

        return ajuste == DueDateAdjustment.PreviousBusinessDay
            ? data.AddDays(data.DayOfWeek == DayOfWeek.Saturday ? -1 : -2)
            : data.AddDays(data.DayOfWeek == DayOfWeek.Saturday ? 2 : 1);
    }

    public static bool CaiNoFimDeSemana(DateOnly data) =>
        data.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    /// <summary>Quantos meses cada ciclo avança. Semanal não passa por aqui.</summary>
    private static int MesesPorCiclo(RecurrenceFrequency frequencia) => frequencia switch
    {
        RecurrenceFrequency.Monthly => 1,
        RecurrenceFrequency.Quarterly => 3,
        RecurrenceFrequency.Semiannual => 6,
        RecurrenceFrequency.Annual => 12,
        _ => 1,
    };
}
