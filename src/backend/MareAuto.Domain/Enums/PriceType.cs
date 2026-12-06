namespace MareAuto.Domain.Enums;

/// <summary>
/// Como o serviço de mão de obra é cobrado (DOMINIO §7; CAT-01). <see cref="Hourly"/> multiplica o
/// valor-hora (do próprio item ou o <c>DefaultHourlyRate</c> da oficina) pelo tempo padrão.
/// </summary>
public enum PriceType
{
    Fixed,
    Hourly,
}
