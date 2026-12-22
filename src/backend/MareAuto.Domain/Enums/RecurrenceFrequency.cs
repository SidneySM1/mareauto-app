namespace MareAuto.Domain.Enums;

/// <summary>
/// De quanto em quanto tempo uma conta fixa se repete. Combina com <c>PayableSchedule.Interval</c>
/// ("a cada N"), então <c>Monthly</c> com intervalo 2 é "a cada dois meses" e não precisa de um
/// valor próprio no enum.
/// </summary>
public enum RecurrenceFrequency
{
    Weekly,
    Biweekly,
    Monthly,
    Quarterly,
    Semiannual,
    Annual,
}
