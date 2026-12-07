using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MareAuto.Infrastructure.Services.Niveis;

/// <summary>
/// O avaliador de regra dos níveis (NIVEIS.md) — <b>um só</b>, usado pela escada do cliente, pela
/// marca Cliente+ e pelos requisitos da equipe. Escrito pelo integrador exatamente por isso: três
/// avaliadores seriam três verdades, e a oficina veria o mesmo número dar resultado diferente
/// dependendo da tela.
///
/// Não é linguagem de script, e isso é decisão (NIVEIS §1.3): regra é uma lista de condições
/// comparando um CAMPO DE MÉTRICA com um valor, combinada por <c>e</c> ou <c>ou</c>. O que a oficina
/// digita na tela não tem como virar código.
///
/// Formato guardado em <c>RulesJson</c> / <c>RequirementsJson</c>:
/// <code>
/// { "modo": "e", "condicoes": [
///     { "campo": "servicos12m",   "op": "&gt;=", "valor": 3 },
///     { "campo": "inadimplente",  "op": "=",  "valor": false },
///     { "modo": "ou", "condicoes": [ … ] }            // um grupo aninhado, um nível só
/// ] }
/// </code>
/// Lista vazia (ou JSON nulo) significa <b>regra que nunca bate</b>, e não "bate sempre": é o que
/// faz a marca Cliente+ nascer manual (NIVEIS §2.2) e o degrau recém-criado não engolir a oficina
/// inteira antes de alguém escrever a condição. O degrau base (ordem 1) não passa por aqui — ele é
/// o "todo mundo" por definição.
/// </summary>
public static class RegrasDeNivel
{
    /// <summary>Aninhamento vai até aqui. Um grupo dentro de um grupo já cobre "A e (B ou C)".</summary>
    public const int ProfundidadeMaxima = 2;

    public const int MaximoDeCondicoes = 24;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Operadores aceitos. Texto usa <c>=</c>/<c>!=</c>/<c>contem</c>; número e data, os de ordem.</summary>
    public static readonly string[] Operadores = ["=", "!=", ">", ">=", "<", "<=", "contem"];

    // ───────────────────────── Modelo ─────────────────────────

    /// <summary>
    /// Um nó da regra: ou uma condição (<see cref="Campo"/> preenchido), ou um grupo
    /// (<see cref="Condicoes"/> preenchido). Os dois ao mesmo tempo é regra inválida.
    /// </summary>
    public sealed class No
    {
        /// <summary>"e" ou "ou" — só vale em grupo.</summary>
        public string? Modo { get; set; }

        public List<No>? Condicoes { get; set; }

        public string? Campo { get; set; }

        public string? Op { get; set; }

        /// <summary>Número, booleano ou texto. Vem do JSON como veio da tela.</summary>
        [JsonConverter(typeof(ValorDeRegraConverter))]
        public object? Valor { get; set; }

        [JsonIgnore]
        public bool EhGrupo => Condicoes is not null;
    }

    /// <summary>Resultado da conferência da regra, para o PUT devolver <c>400 regra_invalida</c> com o motivo.</summary>
    public sealed record Conferencia(bool Ok, string? Erro, int Condicoes);

    // ───────────────────────── Leitura ─────────────────────────

    /// <summary>Lê o JSON guardado; <c>null</c> para vazio, nulo ou ilegível (nunca lança).</summary>
    public static No? Ler(string? json) => TentarLer(json, out var regra) ? regra : null;

    /// <summary>
    /// Separa "sem regra" de "regra ilegível" — os dois saem como <c>null</c> em <see cref="Ler"/>,
    /// e confundir um com o outro recusava a gravação do caso mais comum que existe: a marca
    /// Cliente+ nasce SEM regra, <see cref="Gravar"/> escreve <c>{}</c> para isso, e a conferência
    /// então reclamava de "condição sem campo" num objeto que só queria dizer "nenhuma condição".
    /// </summary>
    /// <returns><c>true</c> quando o JSON é legível (vazio incluído, e aí <paramref name="regra"/> vem <c>null</c>).</returns>
    public static bool TentarLer(string? json, out No? regra)
    {
        regra = null;
        if (string.IsNullOrWhiteSpace(json)) return true;

        try
        {
            var lido = JsonSerializer.Deserialize<No>(json, Json);
            regra = EhVazio(lido) ? null : lido;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// Nó que não é grupo nem condição — literalmente <c>{}</c>, que é como "sem regra" é guardado.
    ///
    /// Exige que <c>Op</c> e <c>Valor</c> também estejam vazios, e não só o campo: condição MEIO
    /// PREENCHIDA (quem escolheu o operador e o valor e ainda não escolheu o campo) não é "sem
    /// regra" — tratar como vazia engoliria em silêncio o que a pessoa estava digitando. Aquilo tem
    /// de voltar como erro, dizendo que falta o campo.
    /// </summary>
    private static bool EhVazio(No? no) =>
        no is null || (no.Condicoes is null && string.IsNullOrWhiteSpace(no.Campo) && no.Op is null && no.Valor is null);

    public static string Gravar(No? regra) => regra is null ? "{}" : JsonSerializer.Serialize(regra, Json);

    // ───────────────────────── Avaliação ─────────────────────────

    /// <summary>
    /// A regra bate para estas métricas? Regra ausente ou sem condição devolve <c>false</c> (ver o
    /// resumo da classe). Campo que não existe no dicionário é condição FALSA, não erro: a oficina
    /// desligar o módulo financeiro não pode derrubar o cálculo do nível — só deixa de pontuar.
    /// </summary>
    public static bool Bate(No? regra, IReadOnlyDictionary<string, object?> metricas)
    {
        if (regra is null) return false;
        if (regra.EhGrupo) return BateGrupo(regra, metricas, 1);
        return !string.IsNullOrWhiteSpace(regra.Campo) && BateCondicao(regra, metricas);
    }

    /// <summary>Mesmo que <see cref="Bate"/>, direto do JSON guardado.</summary>
    public static bool Bate(string? json, IReadOnlyDictionary<string, object?> metricas) => Bate(Ler(json), metricas);

    private static bool BateGrupo(No grupo, IReadOnlyDictionary<string, object?> metricas, int profundidade)
    {
        var filhos = grupo.Condicoes ?? [];
        if (filhos.Count == 0) return false;

        var ou = string.Equals(grupo.Modo, "ou", StringComparison.OrdinalIgnoreCase);
        foreach (var filho in filhos)
        {
            var bate = filho.EhGrupo
                ? profundidade < ProfundidadeMaxima && BateGrupo(filho, metricas, profundidade + 1)
                : BateCondicao(filho, metricas);

            if (ou && bate) return true;
            if (!ou && !bate) return false;
        }

        return !ou;
    }

    private static bool BateCondicao(No c, IReadOnlyDictionary<string, object?> metricas)
    {
        if (string.IsNullOrWhiteSpace(c.Campo)) return false;
        if (!metricas.TryGetValue(c.Campo, out var atual)) return false;

        var op = (c.Op ?? "=").Trim();

        // Booleano: só igualdade faz sentido ("não inadimplente", "tem plano preventivo").
        if (atual is bool b || c.Valor is bool)
        {
            var esperado = ComoBool(c.Valor);
            var tem = atual is bool ab ? ab : ComoBool(atual);
            return op == "!=" ? tem != esperado : tem == esperado;
        }

        // Número (inclui dinheiro e percentual): compara em decimal para não perder centavo.
        if (ComoDecimal(atual) is { } esquerda && ComoDecimal(c.Valor) is { } direita)
            return op switch
            {
                "=" => esquerda == direita,
                "!=" => esquerda != direita,
                ">" => esquerda > direita,
                ">=" => esquerda >= direita,
                "<" => esquerda < direita,
                "<=" => esquerda <= direita,
                _ => false,
            };

        // Texto: igualdade sem diferenciar caixa, e "contem" para lista de rótulos.
        var textoAtual = atual?.ToString() ?? string.Empty;
        var textoEsperado = c.Valor?.ToString() ?? string.Empty;
        return op switch
        {
            "=" => string.Equals(textoAtual, textoEsperado, StringComparison.OrdinalIgnoreCase),
            "!=" => !string.Equals(textoAtual, textoEsperado, StringComparison.OrdinalIgnoreCase),
            "contem" => textoAtual.Contains(textoEsperado, StringComparison.OrdinalIgnoreCase),
            _ => false,
        };
    }

    // ───────────────────────── Conferência (para o PUT) ─────────────────────────

    /// <summary>
    /// A regra é gravável? Confere operador, profundidade, tamanho e — o que mais importa — se todo
    /// <c>campo</c> existe no catálogo de métricas daquele lado. Campo escrito errado na tela viraria
    /// condição eternamente falsa e ninguém descobriria o motivo.
    /// </summary>
    public static Conferencia Conferir(No? regra, IReadOnlyCollection<string> camposValidos)
    {
        if (regra is null) return new Conferencia(true, null, 0);

        var total = 0;
        var erro = Conferir(regra, camposValidos, 1, ref total);
        if (erro is not null) return new Conferencia(false, erro, total);
        if (total > MaximoDeCondicoes) return new Conferencia(false, $"A regra passou de {MaximoDeCondicoes} condições.", total);
        return new Conferencia(true, null, total);
    }

    public static Conferencia ConferirJson(string? json, IReadOnlyCollection<string> camposValidos) =>
        TentarLer(json, out var regra)
            ? Conferir(regra, camposValidos)
            : new Conferencia(false, "A regra não está num formato que o sistema entenda.", 0);

    private static string? Conferir(No no, IReadOnlyCollection<string> camposValidos, int profundidade, ref int total)
    {
        if (no.EhGrupo)
        {
            if (profundidade > ProfundidadeMaxima) return "A regra tem grupos demais dentro de grupos.";
            if (no.Modo is not null && !string.Equals(no.Modo, "e", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(no.Modo, "ou", StringComparison.OrdinalIgnoreCase))
                return $"\"{no.Modo}\" não é um modo de regra (use \"e\" ou \"ou\").";

            foreach (var filho in no.Condicoes!)
            {
                var erro = Conferir(filho, camposValidos, profundidade + 1, ref total);
                if (erro is not null) return erro;
            }

            return null;
        }

        total++;

        if (string.IsNullOrWhiteSpace(no.Campo)) return "Tem uma condição sem campo.";
        if (!camposValidos.Contains(no.Campo)) return $"\"{no.Campo}\" não é uma métrica deste tipo de nível.";
        if (no.Op is not null && Array.IndexOf(Operadores, no.Op.Trim()) < 0) return $"\"{no.Op}\" não é um operador aceito.";
        if (no.Valor is null) return $"A condição de \"{no.Campo}\" está sem valor.";

        return null;
    }

    // ───────────────────────── Texto da regra (para o histórico) ─────────────────────────

    /// <summary>
    /// A regra em português, para virar o <c>Reason</c> do histórico ("3 serviços em 12 meses e não
    /// inadimplente"). O histórico guarda o MOTIVO em texto porque a regra muda com o tempo: guardar
    /// só o id do degrau deixaria o histórico sem sentido depois que a oficina reescrevesse a régua.
    /// </summary>
    public static string Descrever(No? regra, IReadOnlyDictionary<string, string> rotulos)
    {
        if (regra is null) return "sem regra";
        if (!regra.EhGrupo) return DescreverCondicao(regra, rotulos);

        var filhos = regra.Condicoes ?? [];
        if (filhos.Count == 0) return "sem regra";

        var juncao = string.Equals(regra.Modo, "ou", StringComparison.OrdinalIgnoreCase) ? " ou " : " e ";
        var partes = filhos.Select(f => f.EhGrupo ? $"({Descrever(f, rotulos)})" : DescreverCondicao(f, rotulos));
        return string.Join(juncao, partes);
    }

    private static string DescreverCondicao(No c, IReadOnlyDictionary<string, string> rotulos)
    {
        var campo = c.Campo is { } k && rotulos.TryGetValue(k, out var r) ? r : c.Campo ?? "?";

        // Booleano com `!=` inverte o sentido: `inadimplente != false` significa "É inadimplente".
        // Sem esta conta o histórico dizia "não inadimplente" para o cliente que estava devendo —
        // texto invertido no único lugar que explica por que o nível mudou.
        if (c.Valor is bool b)
        {
            var esperado = (c.Op ?? "=").Trim() == "!=" ? !b : b;
            return esperado ? campo : $"não {campo.ToLowerInvariant()}";
        }

        var valor = c.Valor switch
        {
            null => "?",
            decimal d => d.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR")),
            double d => d.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR")),
            _ => c.Valor.ToString() ?? "?",
        };

        var op = (c.Op ?? "=").Trim() switch
        {
            ">=" => "≥",
            "<=" => "≤",
            "!=" => "≠",
            "contem" => "contém",
            var outro => outro,
        };

        return $"{campo} {op} {valor}";
    }

    // ───────────────────────── Conversões ─────────────────────────

    private static bool ComoBool(object? v) => v switch
    {
        null => false,
        bool b => b,
        string s => string.Equals(s, "true", StringComparison.OrdinalIgnoreCase) || s == "1",
        _ => ComoDecimal(v) is { } d && d != 0m,
    };

    private static decimal? ComoDecimal(object? v) => v switch
    {
        null => null,
        decimal d => d,
        int i => i,
        long l => l,
        double d => (decimal)d,
        float f => (decimal)f,
        bool => null,
        string s when decimal.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out var d) => d,
        _ => null,
    };

    /// <summary>
    /// Converte o <c>valor</c> do JSON para número, booleano ou texto — e NÃO para
    /// <c>JsonElement</c>. Sem isto, `object?` guardaria um `JsonElement` descartado e toda
    /// comparação cairia no ramo de texto.
    /// </summary>
    private sealed class ValorDeRegraConverter : JsonConverter<object?>
    {
        public override object? Read(ref Utf8JsonReader reader, Type tipo, JsonSerializerOptions opcoes) => reader.TokenType switch
        {
            JsonTokenType.True => true,
            JsonTokenType.False => false,
            JsonTokenType.Number => reader.TryGetDecimal(out var d) ? d : reader.GetDouble(),
            JsonTokenType.String => reader.GetString(),
            JsonTokenType.Null => null,
            _ => null,
        };

        public override void Write(Utf8JsonWriter writer, object? valor, JsonSerializerOptions opcoes)
        {
            switch (valor)
            {
                case null:
                    writer.WriteNullValue();
                    break;
                case bool b:
                    writer.WriteBooleanValue(b);
                    break;
                case decimal d:
                    writer.WriteNumberValue(d);
                    break;
                case double db:
                    writer.WriteNumberValue(db);
                    break;
                case int i:
                    writer.WriteNumberValue(i);
                    break;
                case long l:
                    writer.WriteNumberValue(l);
                    break;
                default:
                    writer.WriteStringValue(valor.ToString());
                    break;
            }
        }
    }
}
