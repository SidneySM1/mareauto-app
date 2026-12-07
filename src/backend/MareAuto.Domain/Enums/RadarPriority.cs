namespace MareAuto.Domain.Enums;

/// <summary>
/// Faixa da sugestão do Radar (DOMINIO §5.2–§5.3): é a MAIOR faixa entre os sinais detectados, e
/// define a base da pontuação (Crítica 400 · Alta 300 · Média 200 · Baixa 100) e a ordem do deck
/// (Crítica sempre nas três primeiras posições).
///
/// Quem decide a faixa são as REGRAS, nunca a IA (IA.md §9, garantias do pipeline).
/// </summary>
public enum RadarPriority
{
    /// <summary>Segurança: freio, correia dentada, fluido de freio, pneu, item de segurança recusado.</summary>
    Critical,

    /// <summary>Mecânica vencida: óleo, filtros, velas, bateria, revisão geral, recusa recomendada, reativação.</summary>
    High,

    /// <summary>Preventiva próxima, alinhamento, arrefecimento, câmbio, garantia vencendo, sazonal.</summary>
    Medium,

    /// <summary>Relacionamento: contato frio, km parado, pedido de avaliação.</summary>
    Low,
}
