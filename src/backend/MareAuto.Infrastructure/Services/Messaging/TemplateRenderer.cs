using System.Globalization;
using System.Text.RegularExpressions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Events;

namespace MareAuto.Infrastructure.Services.Messaging;

/// <summary>
/// Renderiza o corpo de um <see cref="MessageTemplate"/> (NOTIFICACOES §2 e §7):
/// <c>{{a.b}}</c> e bloco condicional <c>{{#a.b}}…{{/a.b}}</c> (sem aninhamento), formatos pt-BR
/// (dinheiro <c>R$ 1.289,90</c>, data <c>06/12/2026</c>, hora <c>14:30</c>).
/// </summary>
public interface ITemplateRenderer
{
    RenderResult Render(string body, IReadOnlyDictionary<string, object?> vars);

    /// <summary>Mesma renderização com o fuso do tenant para as datas (NOTIFICACOES §6).</summary>
    RenderResult Render(string body, IReadOnlyDictionary<string, object?> vars, TimeZoneInfo? fuso);
}

/// <summary>
/// Resultado: texto final, variáveis desconhecidas (avisos da prévia; NUNCA quebram o envio) e se o
/// texto precisou ser cortado no limite de <see cref="MessageTemplate.TamanhoMaximo"/>.
/// </summary>
public sealed record RenderResult(string Text, IReadOnlyList<string> UnknownVariables, bool Truncated = false)
{
    public bool TemAvisos => UnknownVariables.Count > 0;

    /// <summary>Avisos em pt-BR como a API §15.1 devolve ("Variável desconhecida: {{cliente.apelido}}").</summary>
    public IReadOnlyList<string> Avisos =>
        UnknownVariables.Select(v => $"Variável desconhecida: {{{{{v}}}}}").ToList();
}

/// <summary>
/// Implementação sem dependência: só texto e cultura. Uma variável desconhecida fica vazia e gera
/// aviso — mensagem ao cliente não para porque alguém digitou <c>{{cliente.apelido}}</c>.
/// </summary>
public sealed class TemplateRenderer : ITemplateRenderer
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    // Bloco condicional: {{#a.b}} miolo {{/a.b}} — sem aninhamento, de propósito (NOTIFICACOES §2).
    private static readonly Regex Bloco = new(
        @"\{\{#\s*(?<chave>[A-Za-z0-9_][A-Za-z0-9_.]*)\s*\}\}(?<miolo>.*?)\{\{/\s*\k<chave>\s*\}\}",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex Variavel = new(
        @"\{\{\s*(?<chave>[A-Za-z0-9_][A-Za-z0-9_.]*)\s*\}\}",
        RegexOptions.Compiled);

    public RenderResult Render(string body, IReadOnlyDictionary<string, object?> vars) =>
        Render(body, vars, null);

    public RenderResult Render(string body, IReadOnlyDictionary<string, object?> vars, TimeZoneInfo? fuso)
    {
        if (string.IsNullOrEmpty(body)) return new RenderResult(string.Empty, []);

        var desconhecidas = new List<string>();

        // 1) Blocos primeiro: um bloco falso leva o miolo (e as variáveis de dentro) embora.
        var comBlocos = Bloco.Replace(body, m =>
        {
            var chave = m.Groups["chave"].Value;
            if (!vars.TryGetValue(chave, out var valor))
            {
                Avisar(desconhecidas, chave);
                return string.Empty;
            }
            return EhVerdadeiro(valor) ? m.Groups["miolo"].Value : string.Empty;
        });

        // 2) Variáveis, em UMA passada: valor que contenha "{{…}}" (texto do cliente) não é reinterpretado.
        var texto = Variavel.Replace(comBlocos, m =>
        {
            var chave = m.Groups["chave"].Value;
            if (!vars.TryGetValue(chave, out var valor))
            {
                Avisar(desconhecidas, chave);
                return string.Empty;
            }
            return Formatar(valor, fuso);
        });

        texto = LimparEspacos(texto);

        var truncado = texto.Length > MessageTemplate.TamanhoMaximo;
        if (truncado) texto = texto[..(MessageTemplate.TamanhoMaximo - 1)].TrimEnd() + "…";

        return new RenderResult(texto, desconhecidas, truncado);
    }

    private static void Avisar(List<string> acc, string chave)
    {
        // Chave reservada (_link, _destinatarios.*) não é variável de template: não vira aviso nem texto.
        if (chave.Length > 0 && chave[0] == DomainEventKeys.Prefixo) return;
        if (!acc.Contains(chave, StringComparer.Ordinal)) acc.Add(chave);
    }

    /// <summary>Bool <c>true</c>, número ≠ 0, string não vazia, lista não vazia (NOTIFICACOES §2).</summary>
    public static bool EhVerdadeiro(object? valor) => valor switch
    {
        null => false,
        bool b => b,
        string s => !string.IsNullOrWhiteSpace(s),
        decimal d => d != 0m,
        double d => d != 0d,
        float f => f != 0f,
        int i => i != 0,
        long l => l != 0L,
        short s => s != 0,
        byte b => b != 0,
        System.Collections.IEnumerable e => e.GetEnumerator().MoveNext(),
        _ => true,
    };

    /// <summary>Formatos de NOTIFICACOES §2. Bool existe só para bloco condicional: em <c>{{…}}</c> fica vazio.</summary>
    public static string Formatar(object? valor, TimeZoneInfo? fuso = null) => valor switch
    {
        null => string.Empty,
        string s => s,
        bool => string.Empty,
        decimal d => Dinheiro(d),
        double d => Dinheiro((decimal)d),
        float f => Dinheiro((decimal)f),
        DateOnly d => d.ToString("dd/MM/yyyy", PtBr),
        TimeOnly t => t.ToString("HH\\:mm", PtBr),
        DateTime dt => FormatarData(dt, fuso),
        DateTimeOffset dto => FormatarData(dto.UtcDateTime, fuso),
        Guid g => g.ToString(),
        System.Collections.IEnumerable e when valor is not string =>
            string.Join(", ", e.Cast<object?>().Select(x => Formatar(x, fuso)).Where(x => x.Length > 0)),
        _ => Convert.ToString(valor, PtBr) ?? string.Empty,
    };

    /// <summary>
    /// <c>R$ 1.289,90</c> com espaço comum. Não usa <c>"C2"</c>: o ICU devolve espaço inquebrável
    /// (U+00A0) depois de "R$", que vira caractere estranho em alguns leitores de WhatsApp.
    /// </summary>
    public static string Dinheiro(decimal valor) => "R$ " + valor.ToString("N2", PtBr);

    private static string FormatarData(DateTime utc, TimeZoneInfo? fuso)
    {
        var local = fuso is null
            ? utc
            : TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), fuso);
        return local.TimeOfDay == TimeSpan.Zero
            ? local.ToString("dd/MM/yyyy", PtBr)
            : local.ToString("dd/MM/yyyy 'às' HH:mm", PtBr);
    }

    /// <summary>
    /// Variável vazia deixa buraco no texto ("ficou em  . Veja"): colapsa espaços repetidos e tira
    /// espaço antes de pontuação, preservando as quebras de linha dos resumos.
    /// </summary>
    private static string LimparEspacos(string texto)
    {
        var sb = new System.Text.StringBuilder(texto.Length);
        foreach (var c in texto)
        {
            if (c == ' ' && sb.Length > 0 && sb[^1] == ' ') continue;
            if (c is '.' or ',' or '!' or '?' or ':' or ';' or ')' && sb.Length > 0 && sb[^1] == ' ') sb.Length--;
            sb.Append(c);
        }
        return sb.ToString().Trim();
    }

    /// <summary>Nomes de variáveis citados no corpo (inclusive as de bloco) — usado pela validação do PUT.</summary>
    public static IReadOnlyList<string> Citadas(string? body)
    {
        if (string.IsNullOrEmpty(body)) return [];
        var chaves = new List<string>();
        foreach (Match m in Bloco.Matches(body))
            Adicionar(chaves, m.Groups["chave"].Value);
        foreach (Match m in Variavel.Matches(body))
            Adicionar(chaves, m.Groups["chave"].Value);
        return chaves;

        static void Adicionar(List<string> acc, string chave)
        {
            if (chave.Length > 0 && chave[0] == DomainEventKeys.Prefixo) return;
            if (!acc.Contains(chave, StringComparer.Ordinal)) acc.Add(chave);
        }
    }
}
