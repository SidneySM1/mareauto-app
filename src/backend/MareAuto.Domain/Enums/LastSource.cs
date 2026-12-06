namespace MareAuto.Domain.Enums;

/// <summary>Origem da ÚLTIMA execução registrada no plano do veículo (DOMINIO §7).</summary>
public enum LastSource
{
    /// <summary>Veio de uma OS entregue (RN-29).</summary>
    ServiceOrder,

    /// <summary>Declarado pelo cliente ("fiz em outra oficina").</summary>
    Declared,

    /// <summary>Sem registro conhecido.</summary>
    Unknown,
}
