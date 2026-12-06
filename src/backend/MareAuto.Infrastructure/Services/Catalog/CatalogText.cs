using System.Globalization;
using System.Text;
using MareAuto.Domain.Entities;

namespace MareAuto.Infrastructure.Services.Catalog;

/// <summary>
/// Normalização de texto do catálogo (CAT-04). A busca precisa achar "oleo" digitando "óleo" e
/// vice-versa, então cada registro guarda um <c>SearchText</c> já minúsculo e sem acento — mantido
/// aqui, no código, e não como coluna gerada com <c>unaccent</c>: assim a MESMA consulta roda no
/// PostgreSQL da API e no SQLite dos testes, e o índice <c>gin_trgm_ops</c> (quando o integrador o
/// criar na migration) continua valendo sobre a coluna.
/// </summary>
public static class CatalogText
{
    /// <summary>"Óleo 5W-30 · Mobil" → "oleo 5w-30 mobil". Devolve string vazia para nulo/vazio.</summary>
    public static string Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return string.Empty;

        var decomposto = texto.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposto.Length);
        var espaco = false;
        foreach (var c in decomposto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;

            if (char.IsLetterOrDigit(c))
            {
                sb.Append(char.ToLowerInvariant(c));
                espaco = false;
            }
            else if (c is '-' or '/' or '.')
            {
                // Guarda os separadores que fazem parte de código de peça ("5W-30", "MB/123").
                sb.Append(c);
                espaco = false;
            }
            else if (!espaco && sb.Length > 0)
            {
                sb.Append(' ');
                espaco = true;
            }
        }
        return sb.ToString().Trim();
    }

    /// <summary>Junta os pedaços que entram na busca, sem repetir e sem campo vazio.</summary>
    public static string Combinar(params string?[] partes)
    {
        var vistos = new List<string>();
        foreach (var parte in partes)
        {
            var normalizado = Normalizar(parte);
            if (normalizado.Length == 0 || vistos.Contains(normalizado)) continue;
            vistos.Add(normalizado);
        }
        var texto = string.Join(' ', vistos);
        return texto.Length <= 780 ? texto : texto[..780];
    }

    public static void Atualizar(ServiceCatalogItem s) =>
        s.SearchText = Combinar([s.Name, s.Code, s.Category, .. s.Synonyms]);

    public static void Atualizar(Part p) =>
        p.SearchText = Combinar([p.Name, p.Sku, p.Manufacturer, p.ManufacturerCode, p.Barcode, p.Application, .. p.Synonyms]);

    public static void Atualizar(Kit k) =>
        k.SearchText = Combinar(k.Name, k.Code, k.Description);

    public static void Atualizar(Supplier f) =>
        f.SearchText = Combinar(f.Name, f.Document, f.ContactName, f.Email);

    /// <summary>
    /// Termo pronto para o <c>LIKE</c> da busca. Não precisa escapar curinga: o
    /// <see cref="Normalizar"/> já derruba <c>%</c> e <c>_</c> (não são letra, dígito nem separador
    /// de código), então nada que o usuário digite vira curinga.
    /// </summary>
    public static string TermoLike(string? q) => Normalizar(q);
}
