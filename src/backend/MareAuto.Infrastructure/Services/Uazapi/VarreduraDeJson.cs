using System.Text.Json;

namespace MareAuto.Infrastructure.Services.Uazapi;

/// <summary>
/// Varredura recursiva e case-insensitive de um JSON (INTEGRACOES §1; APIS-VERIFICADAS §6).
/// A uazapi não publica o envelope das respostas: o mesmo dado aparece em <c>status</c>,
/// <c>state</c>, <c>instance.status</c> ou dentro de um array. Em vez de indexar um caminho fixo,
/// percorremos a árvore procurando pela primeira chave que serve — assim uma mudança de envelope
/// não derruba o envio.
/// </summary>
public static class VarreduraDeJson
{
    /// <summary>Primeira string não vazia em qualquer uma das chaves (em largura, do nível mais raso ao mais fundo).</summary>
    public static string? PrimeiraString(JsonElement raiz, params string[] chaves)
    {
        foreach (var no in EmLargura(raiz))
        {
            if (no.ValueKind != JsonValueKind.Object) continue;
            foreach (var chave in chaves)
            {
                foreach (var prop in no.EnumerateObject())
                {
                    if (!prop.NameEquals(chave) && !string.Equals(prop.Name, chave, StringComparison.OrdinalIgnoreCase)) continue;
                    var valor = ComoTexto(prop.Value);
                    if (!string.IsNullOrWhiteSpace(valor)) return valor;
                }
            }
        }
        return null;
    }

    /// <summary>
    /// Primeira string que, normalizada, está em <paramref name="permitidos"/> — para achar o estado
    /// da sessão (<c>connected|connecting|disconnected|hibernated</c>) onde quer que ele esteja.
    /// </summary>
    public static string? PrimeiroValorPermitido(JsonElement raiz, IReadOnlySet<string> permitidos, params string[] chavesPreferidas)
    {
        // 1ª passada: só as chaves esperadas, que é o caso normal.
        var preferido = PrimeiraString(raiz, chavesPreferidas);
        if (preferido is not null && permitidos.Contains(preferido.Trim().ToLowerInvariant()))
            return preferido.Trim().ToLowerInvariant();

        // 2ª passada: qualquer string da árvore cujo valor seja um dos estados.
        foreach (var no in EmLargura(raiz))
        {
            if (no.ValueKind != JsonValueKind.String) continue;
            var v = no.GetString()?.Trim().ToLowerInvariant();
            if (v is not null && permitidos.Contains(v)) return v;
        }
        return null;
    }

    /// <summary>Todas as strings da árvore que terminem com <paramref name="sufixo"/> (ex.: <c>@s.whatsapp.net</c>).</summary>
    public static IEnumerable<string> StringsTerminandoEm(JsonElement raiz, string sufixo)
    {
        foreach (var no in EmLargura(raiz))
        {
            if (no.ValueKind != JsonValueKind.String) continue;
            var v = no.GetString();
            if (!string.IsNullOrEmpty(v) && v.EndsWith(sufixo, StringComparison.OrdinalIgnoreCase))
                yield return v;
        }
    }

    /// <summary>Todo objeto da árvore, em largura — para achar os itens de uma lista envelopada.</summary>
    public static IEnumerable<JsonElement> Objetos(JsonElement raiz)
    {
        foreach (var no in EmLargura(raiz))
            if (no.ValueKind == JsonValueKind.Object) yield return no;
    }

    /// <summary>Número (string ou number) na primeira chave encontrada.</summary>
    public static long? PrimeiroNumero(JsonElement raiz, params string[] chaves)
    {
        var texto = PrimeiraString(raiz, chaves);
        return long.TryParse(texto, out var n) ? n : null;
    }

    /// <summary>Converte um valor escalar em texto; objeto/array viram <c>null</c>.</summary>
    public static string? ComoTexto(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.String => e.GetString(),
        JsonValueKind.Number => e.ToString(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => null,
    };

    /// <summary>
    /// Percorre a árvore em largura. Largura e não profundidade porque o dado "certo" costuma estar
    /// no nível mais raso: <c>{"status":"connected","instance":{"status":"x"}}</c> deve devolver o primeiro.
    /// </summary>
    public static IEnumerable<JsonElement> EmLargura(JsonElement raiz)
    {
        var fila = new Queue<JsonElement>();
        fila.Enqueue(raiz);
        var visitados = 0;

        while (fila.Count > 0 && visitados++ < 5000)
        {
            var atual = fila.Dequeue();
            yield return atual;

            switch (atual.ValueKind)
            {
                case JsonValueKind.Object:
                    foreach (var p in atual.EnumerateObject()) fila.Enqueue(p.Value);
                    break;
                case JsonValueKind.Array:
                    foreach (var i in atual.EnumerateArray()) fila.Enqueue(i);
                    break;
            }
        }
    }
}
