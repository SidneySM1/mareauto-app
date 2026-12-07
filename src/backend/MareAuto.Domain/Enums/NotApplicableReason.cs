namespace MareAuto.Domain.Enums;

/// <summary>
/// Por que a sugestão não se aplica (DOMINIO §5.5; RAD-05). O motivo é OBRIGATÓRIO porque cada um
/// CORRIGE o dado que gerou a sugestão — é assim que o Radar aprende em vez de insistir:
/// <list type="bullet">
///   <item><see cref="DoneElsewhere"/> → <c>MaintenanceRecord(Declared)</c> dos tipos dos sinais + recálculo do plano;</item>
///   <item><see cref="VehicleSold"/> → <c>Vehicle.Status = Sold</c> (sai do universo);</item>
///   <item><see cref="WrongData"/> → abre a ficha do veículo e descarta os sinais do lote;</item>
///   <item><see cref="CustomerDeclined"/> → <c>CustomerConsent(Marketing, false, Source=Reception)</c>, reversível;</item>
///   <item><see cref="Other"/> → só registra (exige detalhe).</item>
/// </list>
/// Três "não se aplica" seguidos no mesmo código de sinal no tenant disparam <c>radar.rule_review</c>.
/// </summary>
public enum NotApplicableReason
{
    /// <summary>"Já fez em outro lugar."</summary>
    DoneElsewhere,

    /// <summary>"Vendeu o carro."</summary>
    VehicleSold,

    /// <summary>"O dado está errado."</summary>
    WrongData,

    /// <summary>"O cliente pediu para não receber."</summary>
    CustomerDeclined,

    /// <summary>Outro motivo (texto livre obrigatório).</summary>
    Other,
}
