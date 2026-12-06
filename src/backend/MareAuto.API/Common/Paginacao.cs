using System.Text.Json.Serialization;

namespace MareAuto.API.Common;

/// <summary>Página de resultados (API §0): serializa como <c>{ items, total, page, pageSize }</c>.</summary>
public sealed record Page<T>(
    IReadOnlyList<T> Items,
    int Total,
    [property: JsonPropertyName("page")] int Number,
    int PageSize)
{
    public static Page<T> Vazia(ParametrosDePagina p) => new([], 0, p.Page, p.PageSize);
}

/// <summary>Query de lista: <c>page</c> (1), <c>pageSize</c> (20, máx. 100), <c>sort</c> (<c>campo</c> ou <c>-campo</c>), <c>q</c>.</summary>
public sealed record ParametrosDePagina(int Page, int PageSize, string? Sort, string? Q)
{
    public int Skip => (Page - 1) * PageSize;

    /// <summary>Campo do <c>sort</c> sem o sinal; <c>null</c> quando não informado.</summary>
    public string? CampoOrdenacao => string.IsNullOrWhiteSpace(Sort) ? null : Sort.TrimStart('-');

    public bool Descendente => Sort?.StartsWith('-') == true;
}

public static class Paginacao
{
    public const int TamanhoPadrao = 20;
    public const int TamanhoMaximo = 100;

    public static ParametrosDePagina Ler(HttpRequest req)
    {
        var q = req.Query;
        var page = int.TryParse(q["page"], out var p) && p >= 1 ? p : 1;
        var size = int.TryParse(q["pageSize"], out var s) ? Math.Clamp(s, 1, TamanhoMaximo) : TamanhoPadrao;
        var sort = q["sort"].FirstOrDefault();
        var busca = q["q"].FirstOrDefault()?.Trim();
        return new ParametrosDePagina(page, size, string.IsNullOrWhiteSpace(sort) ? null : sort.Trim(),
            string.IsNullOrEmpty(busca) ? null : busca);
    }

    public static IQueryable<T> Aplicar<T>(this IQueryable<T> query, ParametrosDePagina p) =>
        query.Skip(p.Skip).Take(p.PageSize);

    public static Page<T> Montar<T>(IReadOnlyList<T> items, int total, ParametrosDePagina p) =>
        new(items, total, p.Page, p.PageSize);
}
