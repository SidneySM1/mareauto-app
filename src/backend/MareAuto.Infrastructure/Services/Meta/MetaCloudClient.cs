using System.Net.Http.Json;
using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Meta;

/// <summary>
/// Cliente HTTP da WhatsApp Cloud API (Graph API da Meta). Espelha a estrutura do
/// <c>UazapiClient</c> — montagem do corpo, tradução do erro e classificação de retry —, porque é o
/// padrão da casa para cliente de integração. A diferença está na origem da credencial: a uazapi lê
/// a linha cifrada do tenant, e a Meta lê a <see cref="ConfiguracaoDaMeta"/>, que é da PLATAFORMA.
///
/// <para>O que é contrato medido e não se negocia:</para>
/// <list type="bullet">
/// <item>autenticação é <c>Authorization: Bearer {token}</c> — a uazapi usa o header <c>token</c>, a Meta não;</item>
/// <item>envio é <c>POST https://graph.facebook.com/v{versao}/{phoneNumberId}/messages</c>;</item>
/// <item>todo corpo leva <c>messaging_product: "whatsapp"</c>; sem isso a Meta devolve 400;</item>
/// <item>o id da mensagem volta em <c>messages[0].id</c> no formato <c>wamid.…</c> — é o que casa com
/// o <c>status</c> que chega depois pelo webhook;</item>
/// <item>o erro vem em <c>error.code</c>, <c>error.error_subcode</c> e <c>error.message</c>, e é por
/// esses códigos (não pelo status HTTP) que se decide repetir — ver <see cref="EhRepetivel"/>;</item>
/// <item>GRUPO não existe na Cloud API: destino <c>…@g.us</c> é recusado aqui, não na rede.</item>
/// </list>
///
/// <para>
/// Fora de <c>Services.Meta</c> ninguém usa esta classe: o sistema conhece só
/// <see cref="IWhatsAppSender"/> (PLANO §6 decisão 55).
/// </para>
/// </summary>
public sealed class MetaCloudClient
{
    /// <summary>
    /// Nome do <c>HttpClient</c> nomeado. O registro (<c>AddHttpClient(MetaCloudClient.HttpClientName,
    /// c => c.Timeout = MetaCloudClient.Timeout)</c>) vive no módulo de Integrações, como o da uazapi.
    /// Se não houver registro, a fábrica devolve um cliente padrão e o tempo máximo continua valendo:
    /// este cliente impõe o <see cref="Timeout"/> por <c>CancellationToken</c>, não pelo
    /// <c>HttpClient.Timeout</c>. Assim o envio nunca fica preso nos 100 s do padrão do .NET.
    /// </summary>
    public const string HttpClientName = "meta";

    /// <summary>
    /// 20 s. Um pouco acima dos 15 s da uazapi porque a Graph API baixa a mídia do cabeçalho
    /// (PDF do orçamento) durante a própria chamada de envio.
    /// </summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    /// <summary>Host da Graph API. Fixo: não é configurável por tenant, e não deve ser.</summary>
    public const string BaseUrl = "https://graph.facebook.com";

    private readonly IHttpClientFactory _http;
    private readonly ConfiguracaoDaMeta _config;
    private readonly ILogger<MetaCloudClient> _log;

    public MetaCloudClient(IHttpClientFactory http, ConfiguracaoDaMeta config, ILogger<MetaCloudClient> log)
    {
        _http = http;
        _config = config;
        _log = log;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // ATENÇÃO, para quem ler isto depois: os métodos abaixo recebem `Guid tenantId` e
    // **NÃO É MULTI-TENANT**. O número do WhatsApp oficial é da PLATAFORMA (mesmo número, mesmos
    // templates, para todas as oficinas) e a credencial vem só da `ConfiguracaoDaMeta`, lida do
    // ambiente. O parâmetro continua na assinatura porque quem chama é `IWhatsAppSender`, que é por
    // tenant em toda implementação — a uazapi, por exemplo, tem uma sessão por oficina. Aqui ele
    // serve para log e para manter o contrato; trocá-lo não troca credencial nenhuma.
    // ─────────────────────────────────────────────────────────────────────────

    /// <inheritdoc cref="ConfiguracaoDaMeta.Configurado"/>
    /// <remarks><paramref name="tenantId"/> não participa: ver a nota acima.</remarks>
    public bool IsConfigured(Guid tenantId) => _config.Configurado;

    // ───────────────────────── Envio ─────────────────────────

    /// <summary>
    /// <c>POST /{phoneNumberId}/messages</c> com o corpo já montado por
    /// <see cref="CorpoDeTemplate"/>, <see cref="CorpoDeTexto"/> ou <see cref="CorpoDeMidia"/>.
    /// </summary>
    public async Task<MetaSendResponse> SendAsync(Guid tenantId, object corpo, CancellationToken ct)
    {
        var (versao, phoneNumberId, token) = Credenciais();
        var json = await EnviarAsync(token, $"{versao}/{phoneNumberId}/messages", HttpMethod.Post, corpo, ct);
        return LerEnvio(json);
    }

    /// <summary>
    /// <c>GET /{phoneNumberId}?fields=display_phone_number,verified_name,quality_rating</c>.
    /// A nota de qualidade é o que avisa ANTES de a Meta limitar o número.
    /// </summary>
    public async Task<MetaNumberInfo> GetNumberAsync(Guid tenantId, CancellationToken ct)
    {
        var (versao, phoneNumberId, token) = Credenciais();
        var rota = $"{versao}/{phoneNumberId}?fields=display_phone_number,verified_name,quality_rating";
        var json = await EnviarAsync(token, rota, HttpMethod.Get, null, ct);
        return LerNumero(json);
    }

    // ───────────────────────── Montagem do corpo (pública para os testes) ─────────────────────────

    /// <summary>
    /// Corpo de um envio por TEMPLATE. Único jeito de iniciar conversa na Meta.
    /// <code>
    /// {"messaging_product":"whatsapp","recipient_type":"individual","to":"5585999990000",
    ///  "type":"template",
    ///  "template":{"name":"koryumm_quote_sent","language":{"code":"pt_BR"},"components":[
    ///    {"type":"header","parameters":[{"type":"document","document":{"link":"…","filename":"orcamento.pdf"}}]},
    ///    {"type":"body","parameters":[{"type":"text","text":"Sidney"}, …]},
    ///    {"type":"button","sub_type":"url","index":"0","parameters":[{"type":"text","text":"TOKEN"}]},
    ///    {"type":"button","sub_type":"quick_reply","index":"1","parameters":[{"type":"payload","payload":"APROVO"}]}]}}
    /// </code>
    /// A ordem dos componentes é cabeçalho → corpo → botões, e os parâmetros do corpo saem na ORDEM
    /// em que vieram: é o que casa <c>{{1}}</c>, <c>{{2}}</c>… A Meta não nomeia parâmetro posicional,
    /// então uma lista fora de ordem produz uma mensagem errada e aprovada — não um erro.
    /// </summary>
    public static object CorpoDeTemplate(string destino, PedidoDeTemplate pedido, TemplateDaMeta? meta)
    {
        var componentes = new List<object>(4);

        if (pedido.Midia is { } midia)
            componentes.Add(new { type = "header", parameters = new object[] { ParametroDeMidia(midia, meta) } });

        if (pedido.Parametros.Count > 0)
        {
            var parametros = pedido.Parametros
                .Select(v => (object)new { type = "text", text = NormalizarParametro(v) })
                .ToArray();
            componentes.Add(new { type = "body", parameters = parametros });
        }

        if (!string.IsNullOrWhiteSpace(pedido.ParametroDoBotao))
        {
            componentes.Add(new
            {
                type = "button",
                sub_type = "url",
                // String e não número: é como a documentação da Meta descreve o campo, e ela aceita
                // os dois. Sempre 0 — ver TemplateDaMeta.IndiceDoBotaoUrl.
                index = TemplateDaMeta.IndiceDoBotaoUrl.ToString(),
                parameters = new object[] { new { type = "text", text = pedido.ParametroDoBotao!.Trim() } },
            });
        }

        // Resposta rápida: o rótulo está no template aprovado, mas o payload é do ENVIO. Sem isto o
        // webhook receberia o texto do botão em vez de APROVO/PARAR/CONFIRMAR, e o backend que já
        // reconhece essas palavras deixaria de reconhecer o toque (docs/meta-templates.md §6.4).
        if (meta is not null)
        {
            var indice = meta.PrimeiraRespostaRapida;
            foreach (var payload in meta.RespostasRapidas)
            {
                componentes.Add(new
                {
                    type = "button",
                    sub_type = "quick_reply",
                    index = indice.ToString(),
                    parameters = new object[] { new { type = "payload", payload } },
                });
                indice++;
            }
        }

        return new
        {
            messaging_product = "whatsapp",
            recipient_type = "individual",
            to = destino,
            type = "template",
            template = new
            {
                name = pedido.Nome.Trim(),
                language = new { code = string.IsNullOrWhiteSpace(pedido.Idioma) ? TemplatesDaMeta.Idioma : pedido.Idioma.Trim() },
                components = componentes,
            },
        };
    }

    /// <summary>
    /// Corpo de TEXTO LIVRE: <c>{"messaging_product":"whatsapp","recipient_type":"individual",
    /// "to":"…","type":"text","text":{"preview_url":false,"body":"…"}}</c>.
    /// Só é aceito DENTRO da janela de 24 h aberta por uma mensagem do cliente — fora dela a Meta
    /// recusa com <c>131047</c> (ver <see cref="MetaWhatsAppSender.SendTextAsync"/>).
    /// <c>preview_url</c> falso de propósito: prévia de link muda a altura da bolha e atrasa a entrega.
    /// </summary>
    public static object CorpoDeTexto(string destino, string texto) => new
    {
        messaging_product = "whatsapp",
        recipient_type = "individual",
        to = destino,
        type = "text",
        text = new { preview_url = false, body = texto },
    };

    /// <summary>
    /// Corpo de MÍDIA por link (<c>image|document|video|audio</c>). <c>caption</c> não existe em
    /// áudio, e <c>filename</c> só existe em documento — mandar campo que o tipo não aceita é 400.
    /// </summary>
    public static object CorpoDeMidia(string destino, MediaMessage media)
    {
        var tipo = TipoDeMidia(media.Type);
        var legenda = string.IsNullOrWhiteSpace(media.Caption) ? null : media.Caption!.Trim();

        object conteudo = tipo switch
        {
            "document" => legenda is null
                ? new { link = media.Url, filename = NomeDeArquivo(media) }
                : (object)new { link = media.Url, filename = NomeDeArquivo(media), caption = legenda },
            "audio" => new { link = media.Url },
            _ => legenda is null ? new { link = media.Url } : (object)new { link = media.Url, caption = legenda },
        };

        var corpo = new Dictionary<string, object?>(5, StringComparer.Ordinal)
        {
            ["messaging_product"] = "whatsapp",
            ["recipient_type"] = "individual",
            ["to"] = destino,
            ["type"] = tipo,
            [tipo] = conteudo,
        };
        return corpo;
    }

    /// <summary>Parâmetro do cabeçalho de mídia de um template. Documento leva <c>filename</c>; imagem não.</summary>
    private static object ParametroDeMidia(MediaMessage midia, TemplateDaMeta? meta)
    {
        // O tipo do cabeçalho é o que a META APROVOU, não o que o chamador mandou: template de
        // DOCUMENT com parâmetro de imagem é recusa garantida.
        var tipo = meta?.CabecalhoDeMidia ?? TipoDeMidia(midia.Type);

        return tipo switch
        {
            "document" => new
            {
                type = "document",
                document = new { link = midia.Url, filename = NomeDeArquivo(midia) },
            },
            "video" => new { type = "video", video = new { link = midia.Url } },
            _ => new { type = "image", image = new { link = midia.Url } },
        };
    }

    private static string NomeDeArquivo(MediaMessage midia) =>
        string.IsNullOrWhiteSpace(midia.FileName) ? "documento.pdf" : midia.FileName!.Trim();

    /// <summary>Tipos aceitos pela Cloud API; o resto vira documento, como na uazapi.</summary>
    public static string TipoDeMidia(string? tipo) => (tipo ?? string.Empty).ToLowerInvariant() switch
    {
        "image" or "imagem" or "foto" => "image",
        "video" or "vídeo" => "video",
        "audio" or "áudio" or "ptt" => "audio",
        _ => "document",
    };

    /// <summary>
    /// Valor de parâmetro aceitável para a Meta. Ela RECUSA parâmetro com quebra de linha, com
    /// tabulação e com quatro espaços seguidos (erro <c>132000</c>/<c>132012</c>), e o texto da
    /// oficina chega formatado para WhatsApp — com linhas. Achatar é melhor que deixar a mensagem
    /// não sair: o cliente lê a mesma frase, em um parágrafo.
    /// </summary>
    public static string NormalizarParametro(string? valor)
    {
        if (string.IsNullOrEmpty(valor)) return string.Empty;

        var achatado = valor.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ');
        while (achatado.Contains("  ", StringComparison.Ordinal))
            achatado = achatado.Replace("  ", " ", StringComparison.Ordinal);

        return achatado.Trim();
    }

    /// <summary>
    /// Destino de envio. Normaliza para <c>55DDDNÚMERO</c> (a Meta aceita E.164 sem <c>+</c>) e
    /// recusa GRUPO: <c>…@g.us</c> não existe na Cloud API — é a razão de a uazapi continuar no
    /// sistema. Lança falha DEFINITIVA, porque repetir não conserta um destino impossível.
    /// </summary>
    public static string NormalizarDestino(string? destino)
    {
        if (string.IsNullOrWhiteSpace(destino))
            throw new MetaException(400, null, null, null, "Destino do WhatsApp vazio.", retryable: false);

        var bruto = destino.Trim();
        if (Telefone.EhGrupo(bruto))
            throw new MetaException(400, null, null, null,
                "A WhatsApp Cloud API não envia para grupo. O aviso em grupo sai pela uazapi.", retryable: false);

        // JID individual já pronto (5585…:52@s.whatsapp.net): fica só a parte do usuário. O sufixo
        // depois dos dois-pontos é o id do APARELHO, não parte do telefone — cortar só no "@"
        // produziria um número de 15 dígitos e um "telefone inválido" sem explicação.
        var arroba = bruto.IndexOf('@');
        if (arroba > 0) bruto = bruto[..arroba];
        var doisPontos = bruto.IndexOf(':');
        if (doisPontos > 0) bruto = bruto[..doisPontos];

        var normalizado = Telefone.Normalizar(bruto);
        if (normalizado is null)
            throw new MetaException(400, null, null, null,
                $"Telefone inválido para WhatsApp: {destino}. Use DDD + número.", retryable: false);

        return normalizado;
    }

    /// <summary>
    /// Versão da Graph API segura para entrar no CAMINHO da URL: só <c>v{maior}.{menor}</c>.
    /// Qualquer outra coisa cai no padrão — texto livre aqui seria um jeito de a configuração
    /// apontar o cliente para outra rota da Graph API.
    /// </summary>
    public static string VersaoValida(string? versao)
    {
        var v = versao?.Trim();
        if (string.IsNullOrEmpty(v)) return ConfiguracaoDaMeta.ApiVersionPadrao;

        if (v[0] is not ('v' or 'V')) return ConfiguracaoDaMeta.ApiVersionPadrao;
        var resto = v[1..].Split('.');
        if (resto.Length != 2) return ConfiguracaoDaMeta.ApiVersionPadrao;
        if (!resto.All(p => p.Length is > 0 and <= 3 && p.All(char.IsAsciiDigit))) return ConfiguracaoDaMeta.ApiVersionPadrao;

        return "v" + resto[0] + "." + resto[1];
    }

    // ───────────────────────── Leitura das respostas (pública para os testes) ─────────────────────────

    /// <summary>
    /// <c>{"messaging_product":"whatsapp","contacts":[{"wa_id":"…"}],"messages":[{"id":"wamid.…"}]}</c>.
    /// O <c>wamid</c> é guardado em <c>OutboxMessage.ProviderMessageId</c>: é a única chave que liga
    /// o envio ao <c>sent/delivered/read/failed</c> que chega depois pelo webhook.
    /// </summary>
    public static MetaSendResponse LerEnvio(JsonDocument? json, int httpStatus = 200)
    {
        if (json is null) return new MetaSendResponse(null, null, httpStatus);
        var raiz = json.RootElement;

        string? id = null;
        if (raiz.TryGetProperty("messages", out var msgs) && msgs.ValueKind == JsonValueKind.Array)
        {
            foreach (var m in msgs.EnumerateArray())
            {
                if (m.ValueKind == JsonValueKind.Object && m.TryGetProperty("id", out var i) && i.ValueKind == JsonValueKind.String)
                {
                    id = i.GetString();
                    break;
                }
            }
        }

        string? waId = null;
        if (raiz.TryGetProperty("contacts", out var contatos) && contatos.ValueKind == JsonValueKind.Array)
        {
            foreach (var c in contatos.EnumerateArray())
            {
                if (c.ValueKind == JsonValueKind.Object && c.TryGetProperty("wa_id", out var w) && w.ValueKind == JsonValueKind.String)
                {
                    waId = w.GetString();
                    break;
                }
            }
        }

        return new MetaSendResponse(id, waId, httpStatus);
    }

    /// <summary>
    /// <c>{"display_phone_number":"+55 85 …","verified_name":"Maré Auto","quality_rating":"GREEN"}</c>.
    /// </summary>
    public static MetaNumberInfo LerNumero(JsonDocument? json)
    {
        if (json is null) return new MetaNumberInfo(null, null, null);
        var raiz = json.RootElement;
        return new MetaNumberInfo(Texto(raiz, "display_phone_number"), Texto(raiz, "verified_name"), Texto(raiz, "quality_rating"));
    }

    /// <summary>
    /// O erro da Meta: <c>{"error":{"message":"…","type":"OAuthException","code":131047,
    /// "error_subcode":2494055,"error_data":{"details":"…"},"fbtrace_id":"…"}}</c>.
    /// Ler isto é o ponto todo: "falhou ao enviar" sem o <c>code</c> da Meta é indepurável — é
    /// impossível distinguir token vencido, template não aprovado e janela de 24 h fechada.
    /// </summary>
    public static MetaErro LerErro(string? corpo)
    {
        if (string.IsNullOrWhiteSpace(corpo)) return MetaErro.Vazio;

        try
        {
            using var doc = JsonDocument.Parse(corpo);
            if (!doc.RootElement.TryGetProperty("error", out var erro) || erro.ValueKind != JsonValueKind.Object)
                return MetaErro.Vazio;

            int? codigo = erro.TryGetProperty("code", out var c) && c.TryGetInt32(out var ci) ? ci : null;
            int? sub = erro.TryGetProperty("error_subcode", out var s) && s.TryGetInt32(out var si) ? si : null;
            var mensagem = Texto(erro, "message");

            string? detalhes = null;
            if (erro.TryGetProperty("error_data", out var dados) && dados.ValueKind == JsonValueKind.Object)
                detalhes = Texto(dados, "details");

            return new MetaErro(codigo, sub, mensagem, detalhes);
        }
        catch (JsonException)
        {
            return MetaErro.Vazio;
        }
    }

    private static string? Texto(JsonElement obj, string nome) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;

    // ───────────────────────── Classificação de retry ─────────────────────────

    /// <summary>
    /// Códigos da Meta que NÃO melhoram com repetição. Repetir aqui é gastar fila e, no caso de
    /// template, insistir num erro que só a aprovação da Meta resolve.
    /// </summary>
    private static readonly IReadOnlySet<int> DefinitivosDaMeta = new HashSet<int>
    {
        0,        // AuthException: token ausente/inválido
        3,        // sem permissão para a chamada (app sem whatsapp_business_messaging)
        10,       // permissão não concedida
        190,      // token expirado ou revogado — o caso mais comum, e é configuração
        200,      // permissão insuficiente
        368,      // número temporariamente bloqueado por violação de política
        131008,   // parâmetro obrigatório ausente
        131009,   // valor de parâmetro inválido
        131021,   // remetente e destinatário são o mesmo número
        131026,   // não é possível entregar (número não tem WhatsApp / não aceita)
        131031,   // conta bloqueada
        131042,   // problema de cobrança na conta (pagamento)
        131045,   // certificado incorreto
        131047,   // janela de 24 h fechada: exige template, texto livre não sai
        131051,   // tipo de mensagem não suportado
        131053,   // falha ao processar a mídia enviada (link ruim, formato ou tamanho)
        133010,   // número não registrado
    };

    /// <summary>Códigos da Meta que são transitórios por definição — a fila repete.</summary>
    private static readonly IReadOnlySet<int> RepetiveisDaMeta = new HashSet<int>
    {
        1,        // API desconhecida / erro transitório do lado da Meta
        2,        // serviço temporariamente indisponível
        4,        // limite de chamadas do app
        80007,    // limite de volume da WABA
        130429,   // limite de taxa de mensagens (throughput)
        131000,   // "algo deu errado" genérico da Meta
        131016,   // serviço temporariamente indisponível
        131048,   // limite de spam: a Meta segurou o envio, mas o número segue válido
        131056,   // limite de par (remetente/destinatário) por tempo
    };

    /// <summary>
    /// Decide se o <c>OutboxWorker</c> deve tentar de novo. O <c>code</c> da Meta manda mais que o
    /// status HTTP, porque a Graph API devolve 400 tanto para "fora da janela de 24 h" (definitivo)
    /// quanto para "limite de taxa" (transitório).
    ///
    /// <para>Ordem da decisão:</para>
    /// <list type="number">
    /// <item>família <c>132xxx</c> → NÃO: é template (inexistente, não aprovado, pausado, parâmetro
    /// em desacordo com o aprovado). Nada disso muda em um minuto; muda com aprovação ou correção.</item>
    /// <item>família <c>133xxx</c> → NÃO: registro/propriedade do número.</item>
    /// <item>código na lista de definitivos → NÃO (<c>190</c> token, <c>131047</c> janela, <c>131026</c> destino).</item>
    /// <item>código na lista de transitórios → SIM (<c>130429</c>, <c>131048</c>, <c>131000</c>, <c>131016</c>).</item>
    /// <item>sem status HTTP (timeout, DNS, conexão) → SIM.</item>
    /// <item><c>429</c> e <c>5xx</c> → SIM.</item>
    /// <item><c>401</c>, <c>403</c> e o resto dos <c>4xx</c> → NÃO.</item>
    /// </list>
    /// </summary>
    public static bool EhRepetivel(int? httpStatus, int? codigoDaMeta)
    {
        if (codigoDaMeta is { } codigo)
        {
            if (codigo is >= 132000 and <= 132999) return false;
            if (codigo is >= 133000 and <= 133999) return false;
            if (DefinitivosDaMeta.Contains(codigo)) return false;
            if (RepetiveisDaMeta.Contains(codigo)) return true;
        }

        if (httpStatus is null) return true;
        if (httpStatus == 429) return true;
        if (httpStatus >= 500) return true;
        return false;
    }

    // ───────────────────────── HTTP ─────────────────────────

    /// <summary>
    /// As credenciais da plataforma. Falha de configuração é DEFINITIVA: repetir não faz aparecer
    /// uma variável de ambiente. As mensagens citam o nome da chave porque quem vai resolver isso é
    /// quem escreve o compose, não quem usa a oficina.
    /// </summary>
    private (string Versao, string PhoneNumberId, string Token) Credenciais()
    {
        if (_config.PhoneNumberId is null)
            throw new MetaException(null, null, null, null,
                $"WhatsApp oficial (Meta) não configurado neste servidor: falta {ConfiguracaoDaMeta.ChavePhoneNumberId} no ambiente.",
                retryable: false);

        if (_config.Token is null)
            throw new MetaException(null, null, null, null,
                $"WhatsApp oficial (Meta) não configurado neste servidor: falta {ConfiguracaoDaMeta.ChaveToken} no ambiente.",
                retryable: false);

        if (_config.PhoneNumberIdValido is not { } phoneNumberId)
            throw new MetaException(null, null, null, null,
                $"{ConfiguracaoDaMeta.ChavePhoneNumberId} inválido: é o phone_number_id do WhatsApp Manager, só dígitos — não o telefone.",
                retryable: false);

        return (_config.ApiVersion, phoneNumberId, _config.Token);
    }

    private async Task<JsonDocument?> EnviarAsync(string token, string rota, HttpMethod metodo, object? corpo, CancellationToken ct)
    {
        var cliente = _http.CreateClient(HttpClientName);
        using var req = new HttpRequestMessage(metodo, $"{BaseUrl}/{rota}");
        req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        if (corpo is not null) req.Content = JsonContent.Create(corpo);

        // O tempo máximo é imposto aqui, e não no HttpClient.Timeout: o registro do cliente nomeado
        // é de outro módulo e um envio preso nos 100 s padrão travaria o lote do OutboxWorker.
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(Timeout);

        HttpResponseMessage resp;
        try
        {
            resp = await cliente.SendAsync(req, HttpCompletionOption.ResponseContentRead, cts.Token);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new MetaException(null, null, null, null,
                $"A Meta não respondeu em {Timeout.TotalSeconds:0} segundos.", retryable: true, inner: ex);
        }
        catch (HttpRequestException ex)
        {
            throw new MetaException(null, null, null, null,
                $"Não foi possível falar com a Meta: {ex.Message}", retryable: true, inner: ex);
        }

        using (resp)
        {
            var texto = await resp.Content.ReadAsStringAsync(ct);

            if (!resp.IsSuccessStatusCode)
            {
                var status = (int)resp.StatusCode;
                var erro = LerErro(texto);
                var repetivel = EhRepetivel(status, erro.Codigo);

                _log.LogWarning(
                    "Meta {Rota} respondeu {Status} · code={Codigo} subcode={Subcodigo} · {Mensagem} · repetir={Repetir}",
                    rota, status, erro.Codigo, erro.Subcodigo, erro.Mensagem ?? "(sem mensagem)", repetivel);

                throw new MetaException(status, erro.Codigo, erro.Subcodigo, texto, Explicar(status, erro), repetivel);
            }

            if (string.IsNullOrWhiteSpace(texto)) return null;
            try { return JsonDocument.Parse(texto); }
            catch (JsonException) { return null; }
        }
    }

    /// <summary>
    /// Mensagem em português para a oficina, SEMPRE com o código da Meta no fim. O código fica na
    /// mensagem de propósito: é o que a gente procura na documentação quando o envio falha, e ele
    /// acaba gravado em <c>OutboxMessage.Error</c>, que é onde se depura meses depois.
    /// </summary>
    public static string Explicar(int status, MetaErro erro)
    {
        var detalhe = erro.Codigo switch
        {
            190 or 0 or 200 or 3 or 10 =>
                "Token da Meta inválido ou expirado. Gere um token de usuário de sistema (o token temporário do painel vence em 24 h) e salve em Integrações.",
            131047 =>
                "Fora da janela de 24 h: a Meta só aceita texto livre até 24 h depois da última mensagem DO CLIENTE. Esta mensagem precisa sair por template aprovado.",
            131026 => "A Meta não conseguiu entregar: o número não tem WhatsApp ou não aceita mensagem da oficina.",
            131042 => "Conta da Meta com pendência de cobrança. Confira a forma de pagamento no WhatsApp Manager.",
            131048 => "A Meta segurou o envio por limite de spam neste número. Vai sair na próxima tentativa.",
            131053 => "A Meta não conseguiu baixar o anexo. Confira se o link do arquivo é público e se o formato é aceito.",
            130429 or 80007 => "Limite de envio da Meta atingido. A fila tenta de novo.",
            368 or 131031 => "Número bloqueado pela Meta por violação de política. Resolva no WhatsApp Manager.",
            >= 132000 and <= 132999 =>
                "Template recusado pela Meta: nome inexistente, ainda não aprovado, pausado, ou parâmetro diferente do aprovado. Confira o catálogo em docs/meta-templates.md.",
            >= 133000 and <= 133999 => "Número não registrado na Cloud API. Conclua o registro no WhatsApp Manager.",
            _ => status switch
            {
                401 or 403 => "A Meta recusou o acesso (token ou permissão do app).",
                429 => "Limite de envio da Meta atingido. A fila tenta de novo.",
                >= 500 => "A Meta está indisponível. A fila tenta de novo.",
                _ => "A Meta recusou o envio.",
            },
        };

        var codigo = erro.Codigo is null
            ? $" (HTTP {status})"
            : erro.Subcodigo is null
                ? $" (Meta {erro.Codigo}, HTTP {status})"
                : $" (Meta {erro.Codigo}/{erro.Subcodigo}, HTTP {status})";

        var original = string.IsNullOrWhiteSpace(erro.Mensagem) ? string.Empty : $" — {erro.Mensagem!.Trim()}";
        return detalhe + codigo + original;
    }
}

/// <summary>Resposta de um envio: <c>messages[0].id</c> (<c>wamid.…</c>) e <c>contacts[0].wa_id</c>.</summary>
public sealed record MetaSendResponse(string? MessageId, string? WaId, int HttpStatus);

/// <summary>
/// O número, como a Meta o vê. <see cref="QualityRating"/> (<c>GREEN|YELLOW|RED|UNKNOWN</c>) é o
/// aviso antecipado: a Meta limita o número depois de ficar em vermelho, não antes.
/// </summary>
public sealed record MetaNumberInfo(string? DisplayPhoneNumber, string? VerifiedName, string? QualityRating);

/// <summary>O objeto <c>error</c> da Graph API, já lido.</summary>
public sealed record MetaErro(int? Codigo, int? Subcodigo, string? Mensagem, string? Detalhes)
{
    public static readonly MetaErro Vazio = new(null, null, null, null);
}

/// <summary>
/// Falha de uma chamada à Cloud API. Guarda o <c>code</c>/<c>error_subcode</c> e o corpo bruto
/// porque é isso que permite depurar depois; <see cref="Retryable"/> já vem decidido por
/// <see cref="MetaCloudClient.EhRepetivel"/> (ou fixado pelo chamador, quando o erro é local — um
/// destino de grupo não deixa de ser impossível por tentar de novo).
/// </summary>
public sealed class MetaException : Exception
{
    private readonly bool? _retryable;

    public MetaException(
        int? statusCode, int? codigo, int? subcodigo, string? corpoBruto, string mensagem,
        bool? retryable = null, Exception? inner = null)
        : base(mensagem, inner)
    {
        StatusCode = statusCode;
        Codigo = codigo;
        Subcodigo = subcodigo;
        CorpoBruto = corpoBruto;
        _retryable = retryable;
    }

    public int? StatusCode { get; }

    /// <summary><c>error.code</c> da Meta.</summary>
    public int? Codigo { get; }

    /// <summary><c>error.error_subcode</c> da Meta.</summary>
    public int? Subcodigo { get; }

    /// <summary>Corpo da resposta como veio, para o log.</summary>
    public string? CorpoBruto { get; }

    public bool Retryable => _retryable ?? MetaCloudClient.EhRepetivel(StatusCode, Codigo);
}
