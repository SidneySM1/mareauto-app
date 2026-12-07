namespace MareAuto.Domain.Enums;

/// <summary>
/// De onde a linha veio (DOMINIO §7). Serve ao relatório ("quanto o Radar faturou", "quanto a IA
/// sugeriu e foi aceito") e à interface, que marca o item sugerido antes de o usuário confirmar.
/// </summary>
public enum QuoteItemSource
{
    /// <summary>Digitado/escolhido por uma pessoa.</summary>
    Manual,

    /// <summary>Veio da explosão de um kit (RN-11).</summary>
    Kit,

    /// <summary>Nasceu da sugestão do Radar que abriu o atendimento (T01).</summary>
    Radar,

    /// <summary>Sugestão da IA (IA-02).</summary>
    Ai,

    /// <summary>"Adicionar ao orçamento" a partir do checklist (RN-25).</summary>
    Checklist,

    /// <summary>Retorno em garantia (RN-28): preço 0 por padrão.</summary>
    Warranty,
}
