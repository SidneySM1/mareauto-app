namespace MareAuto.Domain.Enums;

/// <summary>
/// O que fazer quando o vencimento calculado cai em SÁBADO OU DOMINGO.
///
/// <para>
/// Diz "fim de semana" e nunca "dia útil", e isso é decisão: o sistema não tem calendário de
/// feriados, e oficina de bairro tem feriado MUNICIPAL que tabela nacional nenhuma conhece.
/// Prometer "próximo dia útil" e cair no padroeiro da cidade é pior que não prometer nada.
/// </para>
///
/// <para>
/// O ajuste desloca a OCORRÊNCIA, nunca a âncora da regra — senão um deslocamento arrastaria a
/// série inteira, e o aluguel de todo dia 10 viraria dia 12 depois de alguns meses.
/// </para>
/// </summary>
public enum DueDateAdjustment
{
    /// <summary>
    /// Mantém a data. É o padrão, e é o certo para boleto: título que vence em dia sem expediente
    /// bancário pode ser pago no dia seguinte sem multa.
    /// </summary>
    KeepDay,

    /// <summary>Antecipa para a sexta-feira.</summary>
    PreviousBusinessDay,

    /// <summary>Adia para a segunda-feira.</summary>
    NextBusinessDay,
}
