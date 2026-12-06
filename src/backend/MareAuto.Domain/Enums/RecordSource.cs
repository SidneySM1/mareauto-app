namespace MareAuto.Domain.Enums;

/// <summary>Como o <c>MaintenanceRecord</c> entrou no histórico (DOMINIO §7; MAN-03).</summary>
public enum RecordSource
{
    /// <summary>Item <c>Done</c> com <c>MaintenanceTypeId</c> na entrega da OS (RN-29).</summary>
    ServiceOrder,

    /// <summary>Declarado pelo cliente/recepção (serviço feito fora).</summary>
    Declared,

    /// <summary>Importado de planilha.</summary>
    Imported,

    /// <summary>"Não se aplica · já fiz fora" no Radar (DOMINIO §5.5).</summary>
    Radar,
}
