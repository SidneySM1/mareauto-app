using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Integrations;
using MareAuto.Infrastructure.Services.Radar;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Ai;

/// <summary>Resultado de IA-03: TEXTO para a pessoa revisar. Nada é enviado por este serviço.</summary>
/// <param name="Mensagem">A mensagem, dentro do limite e já validada.</param>
/// <param name="Tom">Tom declarado pela IA ("cordial", "direto"…), só para a tela mostrar.</param>
/// <param name="Fallback">Verdadeiro quando o texto é o determinístico, não o da IA.</param>
/// <param name="Motivo">Por que caiu no fallback, em português.</param>
public sealed record IaMensagemRedigida(string Mensagem, string Tom, bool Fallback, string? Motivo);

/// <summary>
/// IA-03 — redigir mensagem ao cliente (IA.md §6).
///
/// <b>Valida como o Radar valida</b>, e pela mesma razão: a mensagem vai para o WhatsApp de um
/// cliente real, pelo número da oficina.
/// <list type="bullet">
///   <item><b>sem URL</b> — link em mensagem de oficina cheira a golpe e derruba a reputação do número;</item>
///   <item><b>sem "R$"</b> (nem centavos, nem "reais") — preço prometido por um modelo de linguagem é
///   preço que a oficina não combinou; quem quer mandar valor digita na prévia, que é editável;</item>
///   <item><b>no máximo 2 emojis</b> — a oficina é simpática, não é marca de refrigerante;</item>
///   <item><b>com o primeiro nome do cliente</b> e dentro do limite de caracteres — mensagem
///   impessoal e longa não é lida.</item>
/// </list>
/// A validação é literalmente <c>RadarTextService.MensagemValida</c>: duas implementações da mesma
/// regra divergem no primeiro ajuste, e aí uma das duas telas passa a mandar link.
///
/// Falha de qualquer tipo cai no <see cref="Fallback"/> determinístico por objetivo — o texto que a
/// recepção escreveria no balcão —, sempre com <c>Fallback = true</c> para a tela dizer a origem.
/// </summary>
public sealed class IaMensagemService
{
    /// <summary>Timeout de IA-03 (IA.md §1: 15 s).</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    /// <summary>Temperatura de IA-03 (IA.md §1): mais alta, porque aqui se quer variedade de texto.</summary>
    public const double Temperatura = 0.7;

    /// <summary>
    /// Limite da mensagem redigida. É o mesmo teto do <c>messagePreview</c> do Radar (400): IA.md §6
    /// pede "até 4 linhas", e é esse o tamanho de 4 linhas de WhatsApp. O validador compartilhado usa
    /// este limite.
    /// </summary>
    public const int TamanhoMaximo = RadarSuggestion.TamanhoMessagePreview;

    private readonly IKyLlmClient _ia;
    private readonly IaDisponibilidade _disponibilidade;
    private readonly IaFactsBuilder _fatos;
    private readonly ILogger<IaMensagemService> _log;

    public IaMensagemService(IKyLlmClient ia, IaDisponibilidade disponibilidade, IaFactsBuilder fatos,
        ILogger<IaMensagemService> log)
    {
        _ia = ia;
        _disponibilidade = disponibilidade;
        _fatos = fatos;
        _log = log;
    }

    /// <summary>
    /// Redige a mensagem. Nunca lança e nunca devolve erro: o pior caso é o texto determinístico do
    /// objetivo, que a pessoa edita na prévia.
    /// </summary>
    public async Task<IaMensagemRedigida> RedigirAsync(IaContextoDaOs ctx, string objetivo, string? instrucaoLivre,
        CancellationToken ct)
    {
        var alvo = IaTermos.NaLista(objetivo, IaTermos.Objetivos, "livre");
        var primeiroNome = IaFactsBuilder.PrimeiroNome(ctx);

        var (pode, motivo) = await _disponibilidade.PodeUsarAsync(ctx.Os.TenantId, AiUseCase.MessageDraft, ct);
        if (!pode) return Fallback(ctx, alvo, motivo);

        var resultado = await _ia.CompleteJsonAsync(
            ctx.Os.TenantId, AiUseCase.MessageDraft,
            IaPrompts.Mensagem(ctx.NomeDaOficina, primeiroNome),
            _fatos.MontarMensagem(ctx, alvo, instrucaoLivre),
            new KyLlmOptions(Temperature: Temperatura, Timeout: Timeout), ct);

        // AiCallLog é do KyLlmClient: ele registra toda chamada, inclusive a que falhou.
        return Interpretar(resultado, ctx, alvo);
    }

    /// <summary>
    /// Lê e valida a resposta; qualquer violação devolve o fallback. Público porque é O validador —
    /// os testes o exercitam resposta por resposta, sem rede.
    /// </summary>
    public IaMensagemRedigida Interpretar(KyLlmResult resultado, IaContextoDaOs ctx, string objetivo)
    {
        if (!resultado.Ok || resultado.Json is null)
            return Fallback(ctx, objetivo, IntegrationTester.MensagemDeErroDeIa(resultado.ErrorCode));

        var raiz = resultado.Json.RootElement;
        var mensagem = Texto(raiz, "mensagem");
        var primeiroNome = IaFactsBuilder.PrimeiroNome(ctx);

        if (!RadarTextService.MensagemValida(mensagem, primeiroNome, out var motivoDaRecusa))
        {
            _log.LogInformation("IA-03 descartada para a OS {Os}: mensagem inválida ({Motivo}).",
                ctx.Os.Number, motivoDaRecusa);
            return Fallback(ctx, objetivo, MotivoEmPortugues(motivoDaRecusa));
        }

        var tom = Texto(raiz, "tom");
        return new IaMensagemRedigida(
            mensagem!.Trim(),
            string.IsNullOrWhiteSpace(tom) ? "cordial" : tom!.Trim(),
            Fallback: false,
            Motivo: null);
    }

    // ───────────────────────── Fallback determinístico ─────────────────────────

    /// <summary>
    /// Texto por objetivo, sempre disponível.
    ///
    /// IA.md §6 diz "template do evento mais próximo ao objetivo". Aqui o texto é montado em código, e
    /// não renderizando o <c>MessageTemplate</c> do tenant, por um motivo prático: o renderizador do
    /// módulo <c>mensagens</c> precisa do contexto completo de variáveis (cliente, veículo, OS,
    /// links, oficina) que a tela de redação não monta — e um template meio-renderizado chegaria à
    /// prévia com <c>{{cliente.nome}}</c> à vista, o que é pior que uma frase simples. Este texto
    /// passa no MESMO validador da mensagem da IA.
    /// </summary>
    public static IaMensagemRedigida Fallback(IaContextoDaOs ctx, string objetivo, string? motivo)
    {
        var nome = IaFactsBuilder.PrimeiroNome(ctx);
        var oficina = ctx.NomeDaOficina;
        var carro = Carro(ctx);
        // Cliente sem nome cadastrado vira "você" no formatador compartilhado, e "Oi você" não é
        // como ninguém fala: nesse caso a abertura perde o vocativo.
        var abertura = nome == "você" ? $"Oi, aqui é da {oficina}." : $"Oi {nome}, aqui é da {oficina}.";

        var corpo = objetivo switch
        {
            "avisar_atraso" =>
                $"Precisamos de um pouco mais de tempo com o {carro}. Assim que tivermos a nova previsão, avisamos por aqui. Tudo bem para você?",
            "explicar_orcamento" =>
                $"O orçamento do {carro} está pronto e separamos o que é urgente do que pode esperar. Quer que a gente explique item por item?",
            "pedir_autorizacao_item" =>
                $"Olhando o {carro} encontramos um ponto que não estava no combinado e preferimos falar antes de mexer. Podemos te explicar agora?",
            "cobrar_com_delicadeza" =>
                $"Passando para combinar o fechamento do serviço do {carro}. Qual forma fica melhor para você?",
            "agradecer" =>
                $"Obrigado pela confiança em deixar o {carro} com a gente. Qualquer coisa, estamos por aqui. Posso te ajudar em algo mais?",
            "confirmar_agendamento" =>
                $"Confirmando o horário do {carro} com a gente. Fica bom para você ou prefere outro dia?",
            _ =>
                $"Estamos acompanhando o serviço do {carro} e qualquer novidade avisamos por aqui. Pode me dizer se ficou alguma dúvida?",
        };

        var texto = $"{abertura} {corpo}";
        if (texto.Length > TamanhoMaximo) texto = texto[..TamanhoMaximo].TrimEnd();

        return new IaMensagemRedigida(texto, "cordial", Fallback: true, Motivo: motivo);
    }

    /// <summary>"Civic 2008" quando dá; "seu carro" quando o veículo não tem modelo cadastrado.</summary>
    private static string Carro(IaContextoDaOs ctx)
    {
        var v = ctx.Veiculo;
        if (v is null) return "seu carro";

        var familia = string.IsNullOrWhiteSpace(v.ModelFamily) ? v.Model : v.ModelFamily;
        if (string.IsNullOrWhiteSpace(familia)) return "seu carro";

        return v.ModelYear is { } ano ? $"seu {familia} {ano}" : $"seu {familia}";
    }

    /// <summary>Motivo técnico da recusa → frase que a tela mostra.</summary>
    public static string MotivoEmPortugues(string motivo) => motivo switch
    {
        "url" => "A IA colocou um link na mensagem. Usamos o texto padrão; revise antes de enviar.",
        "preco" => "A IA colocou preço na mensagem. Usamos o texto padrão; revise antes de enviar.",
        "emoji" => "A IA exagerou nos emojis. Usamos o texto padrão; revise antes de enviar.",
        "sem_nome" => "A IA não citou o nome do cliente. Usamos o texto padrão; revise antes de enviar.",
        "comprimento" => "A IA escreveu demais para uma mensagem de WhatsApp. Usamos o texto padrão; revise antes de enviar.",
        _ => "A IA respondeu fora do formato. Usamos o texto padrão; revise antes de enviar.",
    };

    private static string? Texto(JsonElement raiz, string chave) =>
        raiz.ValueKind == JsonValueKind.Object && raiz.TryGetProperty(chave, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;
}
