namespace MareAuto.Domain.Enums;

/// <summary>
/// Natureza da categoria de despesa. Continua enum (e não coluna editável) porque o CÓDIGO
/// raciocina sobre ela — o relatório agrupa fixo contra variável — e porque ninguém inventa uma
/// natureza nova de despesa. O que a oficina cria e renomeia é a CATEGORIA
/// (<c>ExpenseCategory</c>), que é entidade justamente por isso.
/// </summary>
public enum ExpenseCategoryKind
{
    /// <summary>Sai todo mês no mesmo valor: aluguel, contador, internet, seguro.</summary>
    Fixed,

    /// <summary>Varia com o movimento: peças, energia, consumíveis, terceirizados.</summary>
    Variable,

    /// <summary>Gente: salário, pró-labore, encargos, comissão.</summary>
    People,

    /// <summary>Imposto e taxa de governo.</summary>
    Taxes,
}
