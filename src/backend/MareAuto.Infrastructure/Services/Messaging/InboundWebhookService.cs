using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Messaging;

/// <summary>
/// Webhook de entrada da uazapi (MSG-11; API §15.4). Regras de ouro:
/// <list type="number">
/// <item>grava o <see cref="InboundMessage"/> BRUTO antes de interpretar — nada se perde;</item>
/// <item>varre o payload de forma TOLERANTE (a uazapi muda o formato entre versões);</item>
/// <item>responde <c>200</c> sempre, inclusive com <c>tenantKey</c> inválido, para não vazar quais
///   oficinas existem.</item>
/// </list>
///
/// <b>Não é mais só da uazapi.</b> A interpretação (opt-out, confirmação, aprovação) vive em
/// <see cref="ProcessarMensagemAsync"/>, que recebe número e conteúdo JÁ extraídos. A Cloud API da
/// Meta tem outro formato de envelope — lido em <c>Services/Meta/WebhookDaMeta.cs</c> — e entra por
/// essa porta. O ganho é justamente não haver segunda cópia das palavras: o
/// <c>button.payload</c> de um template da Meta normalizado é comparado com as MESMAS
/// <see cref="PalavrasDeAprovacao"/>, de modo que um botão escrito "Aprovar tudo" que entrega
/// <c>APROVO</c> aprova igual ao APROVO digitado — e <c>SIM</c> continua não aprovando em nenhum
/// dos dois canais.
/// </summary>
public sealed class InboundWebhookService
{
    private readonly AppDbContext _db;
    private readonly IMessagingLookup _lookup;
    private readonly WebhookTenantKey _chaves;
    private readonly ILogger<InboundWebhookService> _logger;

    /// <summary>
    /// ORC-12. OPCIONAL de propósito: quem recebe a resposta é este módulo, quem sabe aprovar é o
    /// de orçamento — e o webhook não pode cair numa instalação que não tenha o segundo.
    /// </summary>
    private readonly IAprovacaoPorResposta? _aprovacao;

    public InboundWebhookService(AppDbContext db, IMessagingLookup lookup, WebhookTenantKey chaves,
        ILogger<InboundWebhookService> logger, IAprovacaoPorResposta? aprovacao = null)
    {
        _db = db;
        _lookup = lookup;
        _chaves = chaves;
        _logger = logger;
        _aprovacao = aprovacao;
    }

    /// <summary>Palavras que ligam o opt-out (a mensagem precisa ser EXATAMENTE uma delas — v1 de MSG-11).</summary>
    public static readonly string[] PalavrasDeOptOut = ["SAIR", "PARAR"];

    /// <summary>Palavras de confirmação de agendamento.</summary>
    public static readonly string[] PalavrasDeConfirmacao = ["CONFIRMAR", "SIM"];

    /// <summary>
    /// Palavras que APROVAM o orçamento (ORC-12). Exatas, como as outras, e deliberadamente
    /// inequívocas: <c>SIM</c> ficou de fora porque responde a qualquer pergunta da conversa
    /// ("é esse o carro?", "posso ligar agora?") e aprovar serviço por engano custa dinheiro de
    /// alguém. Quem digita APROVO está falando do orçamento.
    /// </summary>
    public static readonly string[] PalavrasDeAprovacao = ["APROVO", "APROVADO", "AUTORIZO"];

    public sealed record Resultado(bool Aceito, Guid? InboundMessageId, string? Interpretacao);

    /// <summary>
    /// Processa um corpo cru. Devolve <c>Aceito=false</c> quando o <c>tenantKey</c> não casa — e o
    /// endpoint responde 200 do mesmo jeito. Não dá <c>SaveChanges</c>: quem chama usa o
    /// <c>IUnitOfWork</c>, para os eventos publicados saírem na mesma transação.
    /// </summary>
    public async Task<Resultado> ProcessarAsync(string tenantKey, string corpoCru, CancellationToken ct)
    {
        var tenant = await TenantAsync(tenantKey, ct);
        if (tenant is null)
        {
            _logger.LogInformation("Webhook da uazapi com tenantKey inválido: ignorado.");
            return new Resultado(false, null, null);
        }

        var (numero, texto) = Varrer(corpoCru);
        return await ProcessarMensagemAsync(tenant, numero, texto, corpoCru, ct);
    }

    /// <summary>
    /// A interpretação propriamente dita, com número e conteúdo já extraídos — é por aqui que entra
    /// o webhook da Meta, cujo envelope é outro (<c>entry[].changes[].value.messages[]</c>) e cujo
    /// conteúdo pode ser o <c>payload</c> de um botão em vez de texto digitado.
    ///
    /// <paramref name="conteudo"/> é tratado exatamente como texto digitado: normalizado com
    /// <c>Trim().ToUpperInvariant()</c> e comparado com as mesmas listas de palavras. Nenhuma lista
    /// mudou para o botão existir — nem precisa, porque na Cloud API o rótulo que o cliente lê e o
    /// payload que chega ao backend são campos separados.
    ///
    /// Não dá <c>SaveChanges</c>: quem chama usa o <c>IUnitOfWork</c>.
    /// </summary>
    public async Task<Resultado> ProcessarMensagemAsync(Tenant tenant, string? numero, string? conteudo,
        string corpoCru, CancellationToken ct)
    {
        var telefone = Telefone.Normalizar(numero);
        var agora = DateTime.UtcNow;

        var entrada = new InboundMessage
        {
            TenantId = tenant.Id,
            FromNumber = telefone ?? (numero ?? string.Empty),
            Text = conteudo,
            ReceivedAt = agora,
            RawJson = Json(corpoCru),
            Interpretation = InboundMessage.InterpretacaoNenhuma,
        };
        _db.InboundMessages.Add(entrada);

        if (telefone is null)
        {
            // Evento de status/entrega do provedor, não mensagem de cliente: guardado e pronto.
            entrada.ProcessedAt = agora;
            return new Resultado(true, entrada.Id, entrada.Interpretation);
        }

        var clientes = await _lookup.ClientesPorTelefoneAsync(tenant.Id, telefone, ct);
        var cliente = clientes.FirstOrDefault();
        if (cliente is null)
        {
            entrada.ProcessedAt = agora;
            return new Resultado(true, entrada.Id, entrada.Interpretation);
        }
        entrada.CustomerId = cliente.Id;

        // UMA variável não-nula para o texto, usada daqui para baixo.
        //
        // Antes `texto` (que é `string?`) seguia direto para `AprovarPelaRespostaAsync`, e o
        // compilador avisava (CS8604). Não era defeito vivo — `palavra` nasce de `texto ?? ""`,
        // então texto nulo dá palavra vazia e nunca casa com APROVO. Mas provar isso exige ler
        // duas linhas distantes e confiar que ninguém vai mexer em nenhuma delas; o aviso some
        // de verdade quando o tipo diz o que o código já garante.
        //
        // `conteudo` é o texto digitado na uazapi e, na Meta, o `button.payload` do template. Daqui
        // para baixo o código não sabe (nem precisa saber) de qual dos dois veio: é a normalização
        // única que faz o botão "Aprovar tudo" valer como a palavra APROVO.
        var recebido = conteudo ?? string.Empty;
        var palavra = recebido.Trim().ToUpperInvariant();

        // SAIR / PARAR exatamente: opt-out de marketing (o restante da interpretação é fase 2).
        if (PalavrasDeOptOut.Contains(palavra))
        {
            entrada.Interpretation = InboundMessage.InterpretacaoOptOut;
            entrada.ProcessedAt = agora;
            await _lookup.DesligarMarketingAsync(tenant.Id, cliente.Id, ct);
            _db.AddEvent(new GenericDomainEvent("customer.opted_out", tenant.Id, "Customer", cliente.Id,
                new Dictionary<string, object?>
                {
                    ["cliente.nome"] = cliente.Nome,
                    ["cliente.primeiroNome"] = cliente.PrimeiroNome,
                    ["resumo.tipoOptOut"] = "as mensagens de marketing (respondeu SAIR no WhatsApp)",
                    [DomainEventKeys.Link] = $"/clientes/{cliente.Id}",
                }));
            return new Resultado(true, entrada.Id, entrada.Interpretation);
        }

        if (PalavrasDeConfirmacao.Contains(palavra))
            entrada.Interpretation = InboundMessage.InterpretacaoConfirmar;

        // Resposta casou com uma OS em Contato/Orçamento enviado: marca "cliente respondeu" e avisa a fila.
        var os = await _lookup.OsAbertaDoClienteAsync(tenant.Id, cliente.Id, ct);
        if (os is not null)
        {
            entrada.MatchedServiceOrderId = os.Id;
            await _lookup.MarcarClienteRespondeuAsync(tenant.Id, os.Id, agora, ct);
            _db.AddEvent(new InboundCustomerRepliedEvent(tenant.Id, os.Id, cliente.Id, cliente.PrimeiroNome,
                os.Numero, recebido, os.AgenteId, os.FilaPapel));

            if (PalavrasDeAprovacao.Contains(palavra))
                await AprovarPelaRespostaAsync(tenant, cliente, os, entrada, recebido, ct);
        }

        entrada.ProcessedAt = agora;
        return new Resultado(true, entrada.Id, entrada.Interpretation);
    }

    /// <summary>
    /// ORC-12 — "responda APROVO". Só aprova quando o conteúdo de agora ainda é o que o cliente
    /// leu; em qualquer outro caso a palavra vira AVISO para a recepção, nunca aprovação.
    ///
    /// O erro que esta função existe para não cometer: tratar "não consegui aprovar" como silêncio.
    /// O cliente acha que autorizou e vai esperar o carro pronto; se ninguém for avisado, a OS fica
    /// parada esperando uma decisão que, para ele, já foi tomada.
    /// </summary>
    private async Task AprovarPelaRespostaAsync(Tenant tenant, ClienteMensagens cliente, OsMensagens os,
        InboundMessage entrada, string texto, CancellationToken ct)
    {
        if (_aprovacao is null) return;

        ResultadoDaAprovacaoPorResposta r;
        try
        {
            r = await _aprovacao.TentarAprovarAsync(new PedidoDeAprovacaoPorResposta(
                tenant.Id, os.Id, cliente.Id, cliente.Nome, texto, entrada.Id, entrada.FromNumber), ct);
        }
        catch (Exception ex)
        {
            // Webhook responde 200 sempre (senão o provedor reenfileira para sempre). Falha aqui
            // não pode derrubar o resto do processamento da mensagem.
            _logger.LogError(ex, "Falha ao aprovar orçamento pela resposta na OS {Os}.", os.Id);
            r = ResultadoDaAprovacaoPorResposta.Nao(MotivoDaAprovacaoPorResposta.Recusada);
        }

        if (r.Aprovou)
        {
            entrada.Interpretation = InboundMessage.InterpretacaoAprovacao;
            return;
        }

        entrada.Interpretation = InboundMessage.InterpretacaoAprovacaoPendente;
        _db.AddEvent(new GenericDomainEvent("quote.reply_needs_check", tenant.Id, "ServiceOrder", os.Id,
            new Dictionary<string, object?>
            {
                ["cliente.nome"] = cliente.Nome,
                ["cliente.primeiroNome"] = cliente.PrimeiroNome,
                ["os.numero"] = os.Numero,
                ["resumo.motivoAprovacao"] = MotivoEmPortugues(r.Motivo),
                [DomainEventKeys.Link] = $"/os/{os.Id}",
            }));
    }

    /// <summary>O motivo como a recepção precisa ler: o que fazer, não o nome do enum.</summary>
    private static string MotivoEmPortugues(MotivoDaAprovacaoPorResposta motivo) => motivo switch
    {
        MotivoDaAprovacaoPorResposta.ConteudoMudouDepoisDoEnvio =>
            "o orçamento mudou depois que foi enviado, então a resposta não vale para o que está na tela hoje. Reenvie e confirme com o cliente",
        MotivoDaAprovacaoPorResposta.SemCarimboDeEnvio =>
            "este orçamento foi enviado antes de a aprovação por resposta existir. Confirme com o cliente e aprove na tela",
        MotivoDaAprovacaoPorResposta.NadaPendente => "não havia item aguardando decisão",
        MotivoDaAprovacaoPorResposta.SemOrcamentoAguardando => "não há orçamento aguardando decisão nesta OS",
        _ => "não foi possível aprovar automaticamente. Confira na tela",
    };

    /// <summary>Tenant do <c>tenantKey</c> (slug + assinatura). <c>null</c> = chave inválida.</summary>
    public async Task<Tenant?> TenantAsync(string? tenantKey, CancellationToken ct)
    {
        var slug = WebhookTenantKey.SlugDe(tenantKey);
        if (slug is null) return null;

        var tenant = await _db.Tenants.IgnoreQueryFilters().FirstOrDefaultAsync(t => t.Slug == slug && t.IsActive, ct);
        if (tenant is null) return null;

        return _chaves.Conferir(tenantKey, tenant.Slug, tenant.Id, tenant.PublicTokenVersion) ? tenant : null;
    }

    // ───────────────────────── varredura tolerante ─────────────────────────

    /// <summary>Onde a uazapi pode ter posto o número de origem (API §15.4).</summary>
    private static readonly string[] CaminhosDoNumero =
        ["from", "sender", "chatid", "chatId", "key.remoteJid", "message.from", "message.sender", "message.chatid", "data.from", "data.sender"];

    /// <summary>Onde a uazapi pode ter posto o texto.</summary>
    private static readonly string[] CaminhosDoTexto =
        ["text", "body", "message.conversation", "caption", "message.text", "message.body", "message.extendedTextMessage.text",
         "data.text", "data.body", "content"];

    /// <summary>
    /// Lê número e texto sem exigir formato: tenta os caminhos conhecidos e, se nenhum servir, varre
    /// o JSON inteiro procurando a primeira string com cara de JID/telefone e a primeira com cara de texto.
    /// </summary>
    public static (string? Numero, string? Texto) Varrer(string corpoCru)
    {
        if (string.IsNullOrWhiteSpace(corpoCru)) return (null, null);

        JsonDocument doc;
        try { doc = JsonDocument.Parse(corpoCru); }
        catch (JsonException) { return (null, null); }

        using (doc)
        {
            var raiz = doc.RootElement;
            if (raiz.ValueKind != JsonValueKind.Object) return (null, null);

            var numero = Primeiro(raiz, CaminhosDoNumero);
            var texto = Primeiro(raiz, CaminhosDoTexto);

            // Mensagem de grupo chega como "numero@g.us": não é cliente respondendo.
            if (numero is not null && numero.Contains("@g.us", StringComparison.OrdinalIgnoreCase))
                numero = null;

            if (numero is not null)
                numero = numero.Split('@')[0].Split(':')[0];

            return (numero, texto);
        }
    }

    private static string? Primeiro(JsonElement raiz, string[] caminhos)
    {
        foreach (var caminho in caminhos)
        {
            var atual = raiz;
            var ok = true;
            foreach (var parte in caminho.Split('.'))
            {
                if (atual.ValueKind != JsonValueKind.Object || !atual.TryGetProperty(parte, out var proximo)) { ok = false; break; }
                atual = proximo;
            }
            if (!ok) continue;
            if (atual.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(atual.GetString()))
                return atual.GetString();
            if (atual.ValueKind == JsonValueKind.Number)
                return atual.ToString();
        }
        return null;
    }

    /// <summary>Guarda o corpo como jsonb válido; payload que não é JSON vira <c>{"raw": "…"}</c>.</summary>
    private static string Json(string corpoCru)
    {
        if (string.IsNullOrWhiteSpace(corpoCru)) return "{}";
        try
        {
            using var doc = JsonDocument.Parse(corpoCru);
            return corpoCru.Length <= 20_000 ? corpoCru : JsonSerializer.Serialize(new { truncado = true });
        }
        catch (JsonException)
        {
            return JsonSerializer.Serialize(new { raw = corpoCru.Length > 2000 ? corpoCru[..2000] : corpoCru });
        }
    }
}
