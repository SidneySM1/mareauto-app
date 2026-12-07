using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Integrations;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Ai;

/// <summary>Uma hipótese do diagnóstico, com a confiança que a IA declarou.</summary>
public sealed record IaHipotese(string Descricao, string Probabilidade);

/// <summary>
/// Resultado de IA-01 (IA.md §4). É <b>APOIO, NÃO LAUDO</b>: nada daqui vira diagnóstico salvo nem
/// item de orçamento sem uma pessoa decidir. Por isso o resultado não é gravado por este serviço.
/// </summary>
/// <param name="Sintomas">O que o cliente descreveu, em frases curtas.</param>
/// <param name="SistemasProvaveis">Valores de <see cref="IaTermos.Sistemas"/>.</param>
/// <param name="Hipoteses">Hipóteses com probabilidade alta/media/baixa.</param>
/// <param name="VerificacoesRecomendadas">O que inspecionar, em ordem.</param>
/// <param name="Urgencia">baixa | media | alta | nao_dirigir.</param>
/// <param name="PerguntasAoCliente">Até 3 perguntas que fecham o diagnóstico.</param>
/// <param name="PrioridadeSugerida">Preenchido com <c>Urgent</c> quando a urgência é <c>nao_dirigir</c> (IA.md §4).</param>
/// <param name="Fallback">Verdadeiro quando o texto NÃO veio da IA (sem chave, sem crédito, resposta inválida).</param>
/// <param name="Motivo">Por que caiu no fallback, em português, para a tela avisar.</param>
public sealed record IaDiagnostico(
    IReadOnlyList<string> Sintomas,
    IReadOnlyList<string> SistemasProvaveis,
    IReadOnlyList<IaHipotese> Hipoteses,
    IReadOnlyList<string> VerificacoesRecomendadas,
    string Urgencia,
    IReadOnlyList<string> PerguntasAoCliente,
    ServiceOrderPriority? PrioridadeSugerida,
    bool Fallback,
    string? Motivo);

/// <summary>
/// IA-01 — queixa do cliente → diagnóstico estruturado (IA.md §4).
///
/// Três regras que mandam aqui:
/// <list type="number">
///   <item><b>Nada é gravado.</b> O serviço devolve a estrutura; quem salva em
///   <c>ServiceOrder.DiagnosisJson</c> é o mecânico, pelo endpoint de diagnóstico da OS, depois de
///   editar. Uma IA que escreve laudo na OS sozinha é uma IA que assina laudo.</item>
///   <item><b>Nada bloqueia o trabalho.</b> IA desligada, sem chave, sem crédito, fora do ar ou
///   respondendo fora do formato → o fallback determinístico (IA.md §4: "formulário manual com os
///   mesmos campos e lista de sintomas comuns por sistema") monta a mesma estrutura a partir das
///   pistas da queixa, com <c>Fallback = true</c> e o motivo em português.</item>
///   <item><b>Listas fechadas.</b> Sistema, probabilidade e urgência fora da lista de IA.md §4 são
///   normalizados para o valor padrão em vez de invalidar a resposta — a tela tem de poder pintar o
///   chip sem conhecer um valor que o modelo inventou.</item>
/// </list>
/// </summary>
public sealed class IaDiagnosticoService
{
    /// <summary>Timeout interativo de IA-01 (IA.md §1: 20 s). Tem gente olhando a tela.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    /// <summary>Temperatura de IA-01 (IA.md §1).</summary>
    public const double Temperatura = 0.3;

    /// <summary>Tetos de tamanho — prompt pequeno, tela legível.</summary>
    public const int MaximoDeSintomas = 8;
    public const int MaximoDeSistemas = 4;
    public const int MaximoDeHipoteses = 6;
    public const int MaximoDeVerificacoes = 10;
    public const int MaximoDePerguntas = 3;
    public const int TamanhoDeFrase = 240;

    private readonly IKyLlmClient _ia;
    private readonly IaDisponibilidade _disponibilidade;
    private readonly IaFactsBuilder _fatos;
    private readonly ILogger<IaDiagnosticoService> _log;

    public IaDiagnosticoService(IKyLlmClient ia, IaDisponibilidade disponibilidade, IaFactsBuilder fatos,
        ILogger<IaDiagnosticoService> log)
    {
        _ia = ia;
        _disponibilidade = disponibilidade;
        _fatos = fatos;
        _log = log;
    }

    /// <summary>
    /// Estrutura a queixa. Nunca lança por causa da IA e nunca devolve erro ao usuário: o pior caso é
    /// o fallback.
    /// </summary>
    public async Task<IaDiagnostico> EstruturarAsync(IaContextoDaOs ctx, string queixa, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(queixa))
            return Fallback(string.Empty, "Escreva o relato do cliente para receber o diagnóstico preliminar.");

        var (pode, motivo) = await _disponibilidade.PodeUsarAsync(ctx.Os.TenantId, AiUseCase.Diagnosis, ct);
        if (!pode) return Fallback(queixa, motivo);

        var resultado = await _ia.CompleteJsonAsync(
            ctx.Os.TenantId, AiUseCase.Diagnosis, IaPrompts.Diagnostico,
            _fatos.MontarDiagnostico(ctx, queixa),
            new KyLlmOptions(Temperature: Temperatura, Timeout: Timeout), ct);

        // O AiCallLog NÃO é gravado aqui: o KyLlmClient já registra toda chamada (sucesso, erro e
        // fallback) com modelo, tokens e duração. Registrar de novo dobraria a estatística de uso.
        return Interpretar(resultado, queixa);
    }

    /// <summary>
    /// Lê e valida a resposta; resposta inútil devolve o fallback. Público porque é O validador — a
    /// parte que os testes exercitam resposta por resposta, sem rede.
    /// </summary>
    public IaDiagnostico Interpretar(KyLlmResult resultado, string queixa)
    {
        if (!resultado.Ok || resultado.Json is null)
            return Fallback(queixa, IntegrationTester.MensagemDeErroDeIa(resultado.ErrorCode));

        var raiz = resultado.Json.RootElement;
        if (raiz.ValueKind != JsonValueKind.Object)
            return Fallback(queixa, IntegrationTester.MensagemDeErroDeIa("json_invalido"));

        var sintomas = Frases(raiz, "sintomas", MaximoDeSintomas);
        var hipoteses = Hipoteses(raiz);
        var verificacoes = Frases(raiz, "verificacoesRecomendadas", MaximoDeVerificacoes);

        // Resposta sem NADA de útil é resposta fora do contrato: a tela ficaria com três blocos
        // vazios e um chip de "escrito pela IA", que é pior que o formulário manual.
        if (sintomas.Count == 0 && hipoteses.Count == 0 && verificacoes.Count == 0)
        {
            _log.LogInformation("IA-01 descartada: resposta sem sintomas, hipóteses nem verificações.");
            return Fallback(queixa, IntegrationTester.MensagemDeErroDeIa("json_invalido"));
        }

        var sistemas = Sistemas(raiz);
        if (sistemas.Count == 0) sistemas = SistemasDaQueixa(queixa);

        var urgencia = IaTermos.NaLista(Texto(raiz, "urgencia"), IaTermos.Urgencias, "media");

        if (verificacoes.Count == 0) verificacoes = VerificacoesDaQueixa(queixa);

        return new IaDiagnostico(
            sintomas,
            sistemas,
            hipoteses,
            verificacoes,
            urgencia,
            Frases(raiz, "perguntasAoCliente", MaximoDePerguntas),
            // IA.md §4: `urgencia=nao_dirigir` SUGERE Priority=Urgent. Sugere — quem muda a
            // prioridade da OS é a pessoa, pelo endpoint da OS.
            urgencia == "nao_dirigir" ? ServiceOrderPriority.Urgent : null,
            Fallback: false,
            Motivo: null);
    }

    // ───────────────────────── Fallback determinístico ─────────────────────────

    /// <summary>
    /// Fallback de IA.md §4: os mesmos campos, preenchidos a partir das pistas da queixa
    /// (<see cref="IaTermos"/>) — sintomas comuns, sistema provável, o que conferir e o que perguntar.
    /// Sem pista nenhuma, entrega a inspeção geral: é o que o mecânico faria de qualquer forma.
    /// </summary>
    public static IaDiagnostico Fallback(string queixa, string? motivo)
    {
        var pistas = IaTermos.PistasDe(queixa);

        var sintomas = Sentencas(queixa).Take(MaximoDeSintomas).ToList();

        var verificacoes = pistas.Count == 0
            ? IaTermos.VerificacoesGerais.ToList()
            : pistas.SelectMany(p => p.Verificacoes).Distinct(StringComparer.Ordinal).Take(MaximoDeVerificacoes).ToList();

        var perguntas = pistas.Count == 0
            ? IaTermos.PerguntasGerais.Take(MaximoDePerguntas).ToList()
            : pistas.SelectMany(p => p.Perguntas).Distinct(StringComparer.Ordinal).Take(MaximoDePerguntas).ToList();

        return new IaDiagnostico(
            sintomas,
            pistas.Select(p => p.Sistema).Distinct(StringComparer.Ordinal).Take(MaximoDeSistemas).ToList(),
            // Sem IA não há hipótese: chutar causa provável a partir de palavra-chave seria inventar
            // laudo. As verificações já dizem por onde começar.
            [],
            verificacoes,
            "media",
            perguntas,
            PrioridadeSugerida: null,
            Fallback: true,
            Motivo: motivo);
    }

    private static List<string> SistemasDaQueixa(string queixa) =>
        IaTermos.PistasDe(queixa).Select(p => p.Sistema).Distinct(StringComparer.Ordinal).Take(MaximoDeSistemas).ToList();

    private static List<string> VerificacoesDaQueixa(string queixa)
    {
        var pistas = IaTermos.PistasDe(queixa);
        return pistas.Count == 0
            ? IaTermos.VerificacoesGerais.ToList()
            : pistas.SelectMany(p => p.Verificacoes).Distinct(StringComparer.Ordinal).Take(MaximoDeVerificacoes).ToList();
    }

    /// <summary>Quebra a queixa em frases curtas — é o que o fallback mostra como "sintomas".</summary>
    private static IEnumerable<string> Sentencas(string queixa)
    {
        var pedacos = queixa.Split(['.', ';', '\n', '!'],
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var pedaco in pedacos)
        {
            var limpo = Cortar(pedaco);
            if (limpo is not null && limpo.Length > 2) yield return limpo;
        }
    }

    // ───────────────────────── Leitura do JSON ─────────────────────────

    private static List<string> Frases(JsonElement raiz, string chave, int teto)
    {
        var lista = new List<string>();
        if (!raiz.TryGetProperty(chave, out var array) || array.ValueKind != JsonValueKind.Array) return lista;

        foreach (var item in array.EnumerateArray())
        {
            if (lista.Count >= teto) break;

            // Modelo distraído devolve {"descricao": "..."} onde o contrato pede string: aproveita.
            var texto = item.ValueKind switch
            {
                JsonValueKind.String => item.GetString(),
                JsonValueKind.Object => Texto(item, "descricao") ?? Texto(item, "texto") ?? Texto(item, "item"),
                _ => null,
            };

            var limpo = Cortar(texto);
            if (limpo is not null && !lista.Contains(limpo, StringComparer.OrdinalIgnoreCase)) lista.Add(limpo);
        }

        return lista;
    }

    private static List<string> Sistemas(JsonElement raiz)
    {
        var lista = new List<string>();
        if (!raiz.TryGetProperty("sistemasProvaveis", out var array) || array.ValueKind != JsonValueKind.Array)
            return lista;

        foreach (var item in array.EnumerateArray())
        {
            if (lista.Count >= MaximoDeSistemas) break;
            if (item.ValueKind != JsonValueKind.String) continue;

            var sistema = IaTermos.NaLista(item.GetString(), IaTermos.Sistemas, "outro");
            if (!lista.Contains(sistema, StringComparer.Ordinal)) lista.Add(sistema);
        }

        return lista;
    }

    private static List<IaHipotese> Hipoteses(JsonElement raiz)
    {
        var lista = new List<IaHipotese>();
        if (!raiz.TryGetProperty("hipoteses", out var array) || array.ValueKind != JsonValueKind.Array) return lista;

        foreach (var item in array.EnumerateArray())
        {
            if (lista.Count >= MaximoDeHipoteses) break;

            var descricao = item.ValueKind switch
            {
                JsonValueKind.String => item.GetString(),
                JsonValueKind.Object => Texto(item, "descricao"),
                _ => null,
            };

            var limpa = Cortar(descricao);
            if (limpa is null) continue;

            var probabilidade = item.ValueKind == JsonValueKind.Object
                ? IaTermos.NaLista(Texto(item, "probabilidade"), IaTermos.Probabilidades, "media")
                : "media";

            lista.Add(new IaHipotese(limpa, probabilidade));
        }

        return lista;
    }

    private static string? Texto(JsonElement no, string chave) =>
        no.ValueKind == JsonValueKind.Object && no.TryGetProperty(chave, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;

    private static string? Cortar(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var limpo = valor.Trim();
        return limpo.Length <= TamanhoDeFrase ? limpo : limpo[..TamanhoDeFrase].TrimEnd();
    }
}
