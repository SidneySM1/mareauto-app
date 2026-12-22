namespace MareAuto.Domain.Common;

/// <summary>
/// Normalização de telefone brasileiro para E.164 sem <c>+</c> (só dígitos com DDI 55),
/// conforme INTEGRACOES §1: remove zero de operadora, exige DDD existente, celular com
/// 9º dígito 9, fixo começando em 2–5; JID de grupo (<c>…@g.us</c>) passa intacto.
/// Inválido devolve <c>null</c> — o endpoint responde <c>400 telefone_invalido</c>.
/// </summary>
public static class Telefone
{
    /// <summary>
    /// DDDs que existem no Brasil. Lista, e não a faixa 11–99: 20, 23, 25, 26, 29, 30, 36,
    /// 39, 40, 50, 52, 56–60, 70, 72, 76, 78, 80 e 90 não existem.
    /// </summary>
    public static readonly IReadOnlySet<string> DddsValidos = new HashSet<string>
    {
        "11","12","13","14","15","16","17","18","19",
        "21","22","24","27","28",
        "31","32","33","34","35","37","38",
        "41","42","43","44","45","46","47","48","49",
        "51","53","54","55",
        "61","62","63","64","65","66","67","68","69",
        "71","73","74","75","77","79",
        "81","82","83","84","85","86","87","88","89",
        "91","92","93","94","95","96","97","98","99",
    };

    /// <summary>Verdadeiro para JID de grupo do WhatsApp (<c>1203…@g.us</c>).</summary>
    public static bool EhGrupo(string? valor) =>
        !string.IsNullOrWhiteSpace(valor) && valor.Trim().EndsWith("@g.us", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Normaliza para <c>55DDDNÚMERO</c>. Devolve <c>null</c> quando não é um telefone
    /// brasileiro plausível. Idempotente: um valor já normalizado volta igual.
    /// </summary>
    public static string? Normalizar(string? entrada)
    {
        if (string.IsNullOrWhiteSpace(entrada)) return null;
        var bruto = entrada.Trim();
        if (EhGrupo(bruto)) return bruto;

        var d = SoDigitos(bruto);
        if (d.Length == 0) return null;

        // Zero de operadora: "0 85 9…" (11/12 dígitos) ou "0 21 85 9…" (13/14 dígitos, com código da operadora).
        if (d[0] == '0')
        {
            if (d.Length is 11 or 12) d = d[1..];
            else if (d.Length is 13 or 14) d = d[3..];
            else return null;
        }

        // Já veio com o DDI: 55 + 10 (fixo) ou 55 + 11 (celular).
        if (d.Length is 12 or 13 && d.StartsWith("55", StringComparison.Ordinal))
            return EhNacional(d[2..]) ? d : null;

        // Nacional sem DDI.
        if (d.Length is 10 or 11)
            return EhNacional(d) ? "55" + d : null;

        return null;
    }

    public static bool TryNormalizar(string? entrada, out string normalizado)
    {
        var r = Normalizar(entrada);
        normalizado = r ?? string.Empty;
        return r is not null;
    }

    /// <summary>Verdadeiro quando <paramref name="entrada"/> normaliza para um telefone válido.</summary>
    public static bool EhValido(string? entrada) => Normalizar(entrada) is not null;

    /// <summary>Celular = 13 dígitos (55 + DDD + 9 dígitos começando em 9).</summary>
    public static bool EhCelular(string? e164)
    {
        var n = Normalizar(e164);
        return n is { Length: 13 } && n[4] == '9';
    }

    /// <summary>
    /// Formato de exibição: <c>(85) 99999-0000</c> ou <c>(85) 3333-4444</c>.
    /// Grupo e valores não normalizáveis voltam como vieram.
    /// </summary>
    public static string Formatar(string? e164)
    {
        var n = Normalizar(e164);
        if (n is null || EhGrupo(n)) return e164 ?? string.Empty;
        var ddd = n[2..4];
        var num = n[4..];
        return num.Length == 9
            ? $"({ddd}) {num[..5]}-{num[5..]}"
            : $"({ddd}) {num[..4]}-{num[4..]}";
    }

    /// <summary>
    /// Versão mascarada para quem não tem <c>clientes.telefone_completo</c>:
    /// <c>(85) 9****-0000</c> (API §0, <c>telefoneMascarado</c>).
    /// </summary>
    public static string Mascarar(string? e164)
    {
        var n = Normalizar(e164);
        if (n is null || EhGrupo(n)) return string.Empty;
        var ddd = n[2..4];
        var num = n[4..];
        return num.Length == 9
            ? $"({ddd}) {num[0]}****-{num[5..]}"
            : $"({ddd}) ****-{num[4..]}";
    }

    /// <summary>
    /// As formas em que um número recebido do WhatsApp pode estar GRAVADO no cadastro.
    ///
    /// <para>
    /// O WhatsApp entrega número brasileiro de celular SEM o nono dígito quando o DDD é 31 ou
    /// maior — <c>558594308471</c> para quem está salvo como <c>5585994308471</c>. É formato
    /// legado da própria plataforma, não erro de ninguém, e <see cref="Normalizar"/> o recusa de
    /// propósito: com 12 dígitos ele exige fixo (começando em 2–5), e celular começa em 6–9.
    /// </para>
    ///
    /// <para>
    /// O que isso custava, medido em 15/12/2026 no banco de produção: <b>179 mensagens recebidas,
    /// 179 sem cliente identificado</b>. Nenhuma, nunca. Com isso não funcionava nada que depende
    /// de saber quem respondeu — o "responda APROVO" do orçamento (ORC-12), o "cliente respondeu"
    /// na OS e, o mais sério, o <b>opt-out por SAIR/PARAR</b>: alguém pedia para não receber mais
    /// e o sistema seguia mandando. Descoberto porque o dono tocou em "Aprovar tudo" no WhatsApp,
    /// o <c>APROVO</c> chegou e a OS continuou esperando.
    /// </para>
    ///
    /// <para>
    /// Devolve as variantes em ordem de preferência, sem repetir. Grupo volta como veio.
    /// </para>
    /// </summary>
    public static IReadOnlyList<string> VariantesDeBusca(string? entrada)
    {
        if (string.IsNullOrWhiteSpace(entrada)) return [];
        var bruto = entrada.Trim();
        if (EhGrupo(bruto)) return [bruto];

        var d = SoDigitos(bruto);
        if (d.Length == 0) return [];

        var fora = new List<string>(4);
        void Juntar(string? v)
        {
            if (!string.IsNullOrWhiteSpace(v) && !fora.Contains(v, StringComparer.Ordinal)) fora.Add(v);
        }

        Juntar(Normalizar(bruto));
        Juntar(d);

        // 55 + DDD + 8 dígitos começando em 6–9: celular a que falta o nono. É o caso da Meta.
        if (d.Length == 12 && d.StartsWith("55", StringComparison.Ordinal)
            && DddsValidos.Contains(d[2..4]) && d[4] is >= '6' and <= '9')
            Juntar(d[..4] + "9" + d[4..]);

        // O contrário, para cadastro antigo salvo sem o 9: tira o nono e tenta também.
        if (d.Length == 13 && d.StartsWith("55", StringComparison.Ordinal)
            && DddsValidos.Contains(d[2..4]) && d[4] == '9')
            Juntar(d[..4] + d[5..]);

        return fora;
    }

    public static string SoDigitos(string valor)
    {
        Span<char> buf = stackalloc char[valor.Length];
        var n = 0;
        foreach (var c in valor)
            if (char.IsAsciiDigit(c)) buf[n++] = c;
        return new string(buf[..n]);
    }

    private static bool EhNacional(string d)
    {
        if (d.Length is not (10 or 11)) return false;
        if (!DddsValidos.Contains(d[..2])) return false;
        return d.Length == 11
            ? d[2] == '9'                       // celular
            : d[2] is >= '2' and <= '5';        // fixo
    }
}
