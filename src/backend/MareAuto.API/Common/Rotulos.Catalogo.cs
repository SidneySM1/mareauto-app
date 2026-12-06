using MareAuto.Domain.Enums;

namespace MareAuto.API.Common;

/// <summary>
/// Rótulos pt-BR do módulo <c>catalogo</c> (DOMINIO §7). Partial de <see cref="Rotulos"/> — espelha
/// <c>src/lib/labels/catalogo.ts</c>.
/// </summary>
public static partial class Rotulos
{
    public static string TipoDePreco(PriceType tipo) => tipo switch
    {
        PriceType.Fixed => "Preço fixo",
        PriceType.Hourly => "Por hora",
        _ => tipo.ToString(),
    };

    /// <summary>Tipo da linha na busca unificada (<c>servico</c>, <c>peca</c>, <c>kit</c>) — API §6.</summary>
    public static string TipoDeCatalogo(string tipo) => tipo switch
    {
        "servico" => "Serviço",
        "peca" => "Peça",
        "kit" => "Kit",
        _ => tipo,
    };

    /// <summary>Unidade de venda da peça; devolve o próprio código quando a oficina criou outra.</summary>
    public static string UnidadeDePeca(string? unidade) => (unidade ?? string.Empty).ToUpperInvariant() switch
    {
        "UN" => "Unidade",
        "L" => "Litro",
        "ML" => "Mililitro",
        "KG" => "Quilo",
        "G" => "Grama",
        "M" => "Metro",
        "PAR" => "Par",
        "JG" => "Jogo",
        "CX" => "Caixa",
        "KIT" => "Kit",
        _ => unidade ?? string.Empty,
    };

    /// <summary>Alvo do reajuste em lote (API §6).</summary>
    public static string AlvoDeReajuste(string alvo) => alvo switch
    {
        "servicos" => "Serviços",
        "pecas" => "Peças",
        _ => alvo,
    };
}
