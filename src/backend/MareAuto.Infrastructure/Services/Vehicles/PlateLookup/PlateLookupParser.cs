using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Infrastructure.Services.Vehicles.Fipe;

namespace MareAuto.Infrastructure.Services.Vehicles.PlateLookup;

/// <summary>
/// Normaliza a resposta CRUA de qualquer provedor de placa em <see cref="VehicleLookupResult"/>
/// (INTEGRACOES §3). Parser TOLERANTE por decisão de projeto: lê as chaves sem diferenciar
/// maiúsculas/acentos, aceita o corpo embrulhado em <c>response</c>/<c>data</c>, e campo ausente é
/// <c>null</c> — NUNCA exceção. O provedor é pago e muda o formato sem avisar; derrubar o cadastro do
/// veículo por causa disso seria o pior resultado possível.
/// </summary>
public static class PlateLookupParser
{
    /// <summary>Converte o JSON cru do provedor; <c>null</c> quando não há nem marca nem modelo nem chassi.</summary>
    public static VehicleLookupResult? Converter(string placaConsultada, string provider, string rawJson)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(rawJson); }
        catch (JsonException) { return null; }

        using (doc)
        {
            var raiz = Desembrulhar(doc.RootElement);

            var marca = TitleCase(Texto(raiz, "MARCA", "marca", "brand"));
            var modeloBruto = Texto(raiz, "MODELO", "modelo", "model");
            var chassi = Documentos.NormalizarVin(Texto(raiz, "chassi", "CHASSI", "chassis", "vin"))
                         ?? Texto(raiz, "chassi", "CHASSI", "chassis", "vin");

            if (marca is null && modeloBruto is null && chassi is null) return null;

            // "HONDA CIVIC LXL": alguns provedores repetem a marca no modelo; tira para a família sair certa.
            var modelo = SemPrefixoDaMarca(modeloBruto, marca);
            var versao = Texto(raiz, "VERSAO", "versao", "SUBMODELO", "submodelo", "version");

            var fipe = MelhorFipe(raiz);
            var fipeCodigo = fipe is null ? null : Texto(fipe.Value, "codigo_fipe", "codigoFipe", "codigo");
            var fipeModelo = fipe is null ? null : Texto(fipe.Value, "texto_modelo", "textoModelo", "modelo");
            var fipeValor = FipePrecos.Converter(fipe is null ? null : Texto(fipe.Value, "texto_valor", "textoValor", "valor"));
            var fipeMes = fipe is null ? null : Texto(fipe.Value, "mes_referencia", "mesReferencia", "referencia");

            var confianca = fipeCodigo is not null ? LookupConfidence.High
                : modelo is not null ? LookupConfidence.Medium
                : LookupConfidence.Low;

            var placa = Placa.Normalizar(Texto(raiz, "placa", "PLACA", "plate")) ?? placaConsultada;

            return new VehicleLookupResult(
                Plate: placa,
                Brand: marca,
                Model: fipeModelo ?? modelo,
                // Provedores de placa mandam tudo em CAIXA ALTA; a família é texto de interface.
                ModelFamily: ModelFamily.NormalizarCaixa(ModelFamily.Derivar(modelo ?? fipeModelo)),
                Version: versao,
                ModelYear: Inteiro(raiz, "anoModelo", "ano_modelo", "anomodelo", "modelYear"),
                ManufactureYear: Inteiro(raiz, "ano", "anoFabricacao", "ano_fabricacao", "manufactureYear"),
                Color: TitleCase(Texto(raiz, "cor", "COR", "color")),
                Fuel: FipePrecos.Combustivel(Texto(raiz, "combustivel", "COMBUSTIVEL", "fuel")
                                             ?? TextoAninhado(raiz, "extra", "combustivel")),
                Chassis: chassi,
                Renavam: Documentos.NormalizarRenavam(Texto(raiz, "renavam", "RENAVAM")),
                City: TitleCase(Texto(raiz, "municipio", "MUNICIPIO", "cidade", "city")),
                State: Texto(raiz, "uf", "UF", "estado", "state")?.ToUpperInvariant(),
                FipeCode: fipeCodigo,
                FipeModelName: fipeModelo,
                FipePrice: fipeValor,
                FipeReferenceMonth: fipeMes,
                Source: provider,
                Confidence: confianca,
                FetchedAt: DateTime.UtcNow,
                RawJson: rawJson);
        }
    }

    /// <summary>Alguns provedores devolvem o veículo dentro de <c>response</c>/<c>data</c>/<c>result</c>.</summary>
    private static JsonElement Desembrulhar(JsonElement raiz)
    {
        foreach (var envelope in new[] { "response", "data", "result", "retorno" })
        {
            if (raiz.ValueKind == JsonValueKind.Object
                && Propriedade(raiz, envelope) is { ValueKind: JsonValueKind.Object } interno)
                return interno;
        }
        return raiz;
    }

    /// <summary>Item de <c>fipe.dados[]</c> com maior <c>score</c>; sem score, o primeiro.</summary>
    private static JsonElement? MelhorFipe(JsonElement raiz)
    {
        var fipe = Propriedade(raiz, "fipe");
        if (fipe is null) return null;

        var dados = fipe.Value.ValueKind == JsonValueKind.Array ? fipe : Propriedade(fipe.Value, "dados");
        if (dados is not { ValueKind: JsonValueKind.Array }) return fipe.Value.ValueKind == JsonValueKind.Object ? fipe : null;

        JsonElement? melhor = null;
        double melhorScore = double.MinValue;
        foreach (var item in dados.Value.EnumerateArray())
        {
            var score = Decimalzinho(item, "score") ?? 0;
            if (melhor is null || score > melhorScore) { melhor = item; melhorScore = score; }
        }
        return melhor;
    }

    // ───────────────────────── leitura tolerante ─────────────────────────

    /// <summary>Propriedade por nome, ignorando caixa, acento, <c>_</c> e <c>-</c>.</summary>
    private static JsonElement? Propriedade(JsonElement obj, string nome)
    {
        if (obj.ValueKind != JsonValueKind.Object) return null;
        var alvo = Chave(nome);
        foreach (var p in obj.EnumerateObject())
            if (Chave(p.Name) == alvo) return p.Value;
        return null;
    }

    private static string Chave(string nome) =>
        ModelFamily.SemAcento(nome).Replace("_", string.Empty).Replace("-", string.Empty).Replace(" ", string.Empty);

    private static string? Texto(JsonElement obj, params string[] nomes)
    {
        foreach (var nome in nomes)
        {
            var v = Propriedade(obj, nome);
            if (v is null) continue;
            var s = v.Value.ValueKind switch
            {
                JsonValueKind.String => v.Value.GetString(),
                JsonValueKind.Number => v.Value.ToString(),
                _ => null,
            };
            if (!string.IsNullOrWhiteSpace(s)) return s.Trim();
        }
        return null;
    }

    private static string? TextoAninhado(JsonElement obj, string pai, params string[] nomes)
    {
        var interno = Propriedade(obj, pai);
        return interno is { ValueKind: JsonValueKind.Object } ? Texto(interno.Value, nomes) : null;
    }

    private static int? Inteiro(JsonElement obj, params string[] nomes)
    {
        var texto = Texto(obj, nomes);
        if (texto is null) return null;
        var digitos = new string(texto.TakeWhile(char.IsAsciiDigit).ToArray());
        return int.TryParse(digitos, out var v) && v is >= 1900 and <= 2100 ? v : null;
    }

    private static double? Decimalzinho(JsonElement obj, string nome)
    {
        var v = Propriedade(obj, nome);
        if (v is null) return null;
        return v.Value.ValueKind switch
        {
            JsonValueKind.Number => v.Value.GetDouble(),
            JsonValueKind.String => double.TryParse(v.Value.GetString(), System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null,
            _ => null,
        };
    }

    /// <summary>"HONDA" → "Honda"; "CAOA CHERY" → "Caoa Chery". Preserva siglas de 2–3 letras (BMW, VW, JAC).</summary>
    internal static string? TitleCase(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var partes = texto.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var saida = partes.Select(p =>
            p.Length <= 3 && p.All(char.IsAsciiLetterOrDigit) && p.All(c => !char.IsLower(c))
                ? p.ToUpperInvariant()
                : char.ToUpperInvariant(p[0]) + p[1..].ToLowerInvariant());
        return string.Join(' ', saida);
    }

    /// <summary>"HONDA CIVIC LXL" com marca "Honda" → "CIVIC LXL".</summary>
    internal static string? SemPrefixoDaMarca(string? modelo, string? marca)
    {
        if (string.IsNullOrWhiteSpace(modelo) || string.IsNullOrWhiteSpace(marca)) return modelo?.Trim();
        var m = ModelFamily.SemAcento(modelo).TrimStart();
        var b = ModelFamily.SemAcento(marca).Trim();
        if (b.Length >= 2 && m.StartsWith(b + " ", StringComparison.Ordinal))
            return modelo.Trim()[(b.Length + 1)..].Trim();
        return modelo.Trim();
    }
}
