namespace MareAuto.Domain.Enums;

/// <summary>
/// Origem de uma leitura de quilometragem (DOMINIO §7; VEI-06). A média diária do veículo só considera
/// registros não-correção (RN-06), independente da origem.
/// </summary>
public enum MileageSource
{
    /// <summary>Entrada do veículo na oficina.</summary>
    CheckIn,
    /// <summary>Entrega ao cliente.</summary>
    Delivery,
    /// <summary>Digitado por alguém da equipe.</summary>
    Manual,
    /// <summary>Informado pelo próprio cliente (link público).</summary>
    Customer,
    /// <summary>Importação por planilha.</summary>
    Import,
    /// <summary>Atualização pedida por uma sugestão do Radar.</summary>
    Radar,
}
