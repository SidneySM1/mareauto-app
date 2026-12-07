namespace MareAuto.Domain.Enums;

/// <summary>Natureza do apontamento de tempo (DOMINIO §7; EXE-02). Gravado como string.</summary>
public enum WorkLogType
{
    /// <summary>Investigação do problema. O primeiro em <c>CheckedIn</c> dispara T10 (RN-22).</summary>
    Diagnosis,

    /// <summary>Execução do serviço aprovado. O primeiro em <c>Approved</c> dispara T19 (RN-22).</summary>
    Work,

    /// <summary>Retrabalho (T27 ou retorno em garantia) — não conta como serviço novo nos relatórios.</summary>
    Rework,
}
