namespace MareAuto.Domain.Enums;

/// <summary>
/// Faixa do NPS para a nota de 0 a 10 da pesquisa de satisfação (SAT-01a). NÃO está em DOMINIO §7
/// porque o documento guarda só a nota crua; o módulo <c>pesquisa</c> precisa do nome da faixa para
/// o rótulo, a cor do chip e a conta do NPS ficarem num lugar só.
/// </summary>
public enum NpsCategory
{
    /// <summary>Nota ≤ 6. Abre tarefa de retorno (<c>survey.low_score</c>).</summary>
    Detractor,

    /// <summary>Nota 7 ou 8: satisfeito, mas não recomenda.</summary>
    Passive,

    /// <summary>Nota ≥ 9. É a quem o link de avaliação pública é oferecido.</summary>
    Promoter,
}

/// <summary>Conta do NPS num lugar só (back e front usam as mesmas faixas).</summary>
public static class NpsCategorias
{
    /// <summary>Menor nota que ainda conta como promotora.</summary>
    public const short NotaPromotor = 9;

    /// <summary>Maior nota que conta como detratora — e o teto que dispara <c>survey.low_score</c>.</summary>
    public const short NotaDetrator = 6;

    public const short NotaMinima = 0;
    public const short NotaMaxima = 10;

    public static NpsCategory De(short nota) => nota switch
    {
        >= NotaPromotor => NpsCategory.Promoter,
        <= NotaDetrator => NpsCategory.Detractor,
        _ => NpsCategory.Passive,
    };

    public static bool NotaValida(int nota) => nota is >= NotaMinima and <= NotaMaxima;

    /// <summary>
    /// NPS clássico: % de promotores − % de detratores, de −100 a 100, arredondado ao inteiro.
    /// Sem respostas não existe NPS (devolve <c>null</c>, e a tela mostra "—" em vez de zero).
    /// </summary>
    public static int? Calcular(int promotores, int neutros, int detratores)
    {
        var total = promotores + neutros + detratores;
        if (total == 0) return null;
        return (int)Math.Round((promotores - detratores) * 100.0 / total, MidpointRounding.AwayFromZero);
    }
}
