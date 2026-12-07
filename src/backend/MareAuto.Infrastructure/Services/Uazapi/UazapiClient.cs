using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Infrastructure.Services.Integrations;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Uazapi;

/// <summary>
/// <see cref="IUazapiClient"/> real (INTEGRACOES §1; APIS-VERIFICADAS §6). Pontos que não são
/// negociáveis e vêm de contrato medido:
/// <list type="bullet">
/// <item>autenticação é o header <c>token</c> — <b>não</b> <c>Authorization: Bearer</c>;</item>
/// <item><c>POST /send/text</c> com <c>{number,text}</c>; <c>POST /send/media</c> com <c>type/file/text/docName</c>;</item>
/// <item>respostas são varridas (<see cref="VarreduraDeJson"/>) em vez de indexadas, porque o envelope varia;</item>
/// <item>número vira só dígitos com DDI (<see cref="Telefone"/>); JID de grupo (<c>@g.us</c>) passa inteiro;</item>
/// <item>401 é token de servidor no lugar do token da instância — erro de configuração, não se repete.</item>
/// </list>
/// Nada fora de <c>Services.Uazapi</c> usa esta classe (PLANO §6 decisão 55).
/// </summary>
public sealed class UazapiClient : IUazapiClient
{
    public const string HttpClientName = "uazapi";
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private static readonly IReadOnlySet<string> EstadosConhecidos =
        new HashSet<string>(StringComparer.Ordinal) { "connected", "connecting", "disconnected", "hibernated" };

    private readonly IHttpClientFactory _http;
    private readonly IIntegrationSettingsReader _config;
    private readonly ILogger<UazapiClient> _log;

    public UazapiClient(IHttpClientFactory http, IIntegrationSettingsReader config, ILogger<UazapiClient> log)
    {
        _http = http;
        _config = config;
        _log = log;
    }

    public bool IsConfigured(Guid tenantId) => _config.IsConfigured(tenantId, IntegrationProviders.Uazapi);

    // ───────────────────────── Envio ─────────────────────────

    public async Task<UazapiSendResponse> SendTextAsync(Guid tenantId, string number, string text, CancellationToken ct)
    {
        var (baseUrl, token) = await CredenciaisAsync(tenantId, ct);
        var destino = NormalizarDestino(number);
        var json = await PostAsync(baseUrl, token, "send/text", new { number = destino, text }, ct);
        return LerEnvio(json);
    }

    public async Task<UazapiSendResponse> SendMediaAsync(Guid tenantId, string number, MediaMessage media, CancellationToken ct)
    {
        var (baseUrl, token) = await CredenciaisAsync(tenantId, ct);
        var destino = NormalizarDestino(number);
        var corpo = new
        {
            number = destino,
            type = TipoDeMidia(media.Type),
            file = media.Url,
            text = media.Caption ?? string.Empty,
            docName = media.FileName,
        };
        var json = await PostAsync(baseUrl, token, "send/media", corpo, ct);
        return LerEnvio(json);
    }

    // ───────────────────────── Estado da instância ─────────────────────────

    public async Task<UazapiInstanceStatus> GetInstanceStatusAsync(Guid tenantId, CancellationToken ct)
    {
        var (baseUrl, token) = await CredenciaisAsync(tenantId, ct);
        return await GetInstanceStatusAsync(baseUrl, token, ct);
    }

    public async Task<UazapiInstanceStatus> GetInstanceStatusAsync(string baseUrl, string token, CancellationToken ct)
    {
        var json = await GetAsync(baseUrl, token, "instance/status", ct);
        return LerEstado(json);
    }

    public async Task<IReadOnlyList<WhatsAppGroup>> ListGroupsAsync(Guid tenantId, CancellationToken ct)
    {
        var (baseUrl, token) = await CredenciaisAsync(tenantId, ct);
        var json = await PostAsync(baseUrl, token, "group/list",
            new { limit = 200, offset = 0, noParticipants = true }, ct);
        return LerGrupos(json);
    }

    // ───────────────────────── Parsers (públicos para os testes) ─────────────────────────

    /// <summary>Primeira chave <c>id|messageid|key.id|messageId</c> da árvore (INTEGRACOES §1).</summary>
    public static UazapiSendResponse LerEnvio(JsonDocument? json, int httpStatus = 200)
    {
        if (json is null) return new UazapiSendResponse(null, null, httpStatus);
        var raiz = json.RootElement;
        var id = VarreduraDeJson.PrimeiraString(raiz, "id", "messageid", "messageId", "key_id");
        var status = VarreduraDeJson.PrimeiraString(raiz, "status", "messageStatus");
        return new UazapiSendResponse(id, status, httpStatus);
    }

    /// <summary>
    /// Estado em <c>status|state|instance.status</c> (ou em qualquer string da árvore cujo valor seja
    /// um dos quatro estados) e número pareado em <c>owner|jid|wid|phone|number</c> ou em qualquer
    /// string com <c>@s.whatsapp.net</c>. <c>@g.us</c> é grupo e nunca é o número pareado.
    /// </summary>
    public static UazapiInstanceStatus LerEstado(JsonDocument? json)
    {
        if (json is null) return new UazapiInstanceStatus("unknown", null, null);
        var raiz = json.RootElement;

        var estado = VarreduraDeJson.PrimeiroValorPermitido(raiz, EstadosConhecidos,
            "status", "state", "connectionStatus", "instanceStatus") ?? "unknown";

        var numero = NumeroPareado(raiz);
        var resumo = Resumir(raiz);
        return new UazapiInstanceStatus(estado, numero, resumo);
    }

    /// <summary>Qualquer objeto com uma string terminada em <c>@g.us</c>; nome = primeira string sem <c>@</c>.</summary>
    public static IReadOnlyList<WhatsAppGroup> LerGrupos(JsonDocument? json)
    {
        if (json is null) return [];
        var grupos = new List<WhatsAppGroup>();
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var obj in VarreduraDeJson.Objetos(json.RootElement))
        {
            string? jid = null;
            string? nome = null;
            foreach (var prop in obj.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.String) continue;
                var v = prop.Value.GetString();
                if (string.IsNullOrWhiteSpace(v)) continue;

                if (jid is null && v.EndsWith("@g.us", StringComparison.OrdinalIgnoreCase)) jid = v;
                else if (nome is null && !v.Contains('@')) nome = v;
            }
            if (jid is null || !vistos.Add(jid)) continue;
            grupos.Add(new WhatsAppGroup(jid, string.IsNullOrWhiteSpace(nome) ? jid.Split('@')[0] : nome));
        }

        return grupos;
    }

    /// <summary>
    /// Destino de envio: grupo passa inteiro; o resto normaliza para <c>55DDDNÚMERO</c>.
    /// Lança <see cref="UazapiException"/> 400 quando não dá para normalizar — o worker não repete.
    /// </summary>
    public static string NormalizarDestino(string? destino)
    {
        if (string.IsNullOrWhiteSpace(destino))
            throw new UazapiException(400, null, "Destino do WhatsApp vazio.");

        var bruto = destino.Trim();
        if (Telefone.EhGrupo(bruto)) return bruto;

        // JID individual já pronto (5585…@s.whatsapp.net): a uazapi quer só os dígitos.
        var arroba = bruto.IndexOf('@');
        if (arroba > 0) bruto = bruto[..arroba];

        var normalizado = Telefone.Normalizar(bruto);
        if (normalizado is null)
            throw new UazapiException(400, null, $"Telefone inválido para WhatsApp: {destino}. Use DDD + número.");

        return normalizado;
    }

    /// <summary>Mapeia o tipo da <see cref="MediaMessage"/> para os valores aceitos pela uazapi.</summary>
    public static string TipoDeMidia(string? tipo) => (tipo ?? string.Empty).ToLowerInvariant() switch
    {
        "image" or "imagem" or "foto" => "image",
        "video" or "vídeo" => "video",
        "audio" or "áudio" or "ptt" => "audio",
        _ => "document",
    };

    /// <summary>
    /// Dígitos do usuário dentro de um JID do WhatsApp, descartando o APARELHO.
    /// </summary>
    /// <remarks>
    /// O formato é <c>usuario[:aparelho]@servidor</c>, e o sufixo depois dos dois-pontos é o id do
    /// dispositivo (celular, WhatsApp Web, Desktop…), não parte do telefone. Cortando só no <c>@</c>
    /// e tirando a pontuação, <c>5585994308471:52@s.whatsapp.net</c> virava
    /// <c>558599430847152</c> — um telefone de 15 dígitos que a oficina olhava e não reconhecia como
    /// o próprio número. Aparecia inteiro na tela de Integrações, logo abaixo de "Sessão conectada",
    /// que é exatamente onde a pessoa confere se pareou o aparelho certo.
    /// </remarks>
    internal static string? DigitosDoJid(string? jid)
    {
        if (string.IsNullOrWhiteSpace(jid)) return null;
        var usuario = jid.Split('@')[0].Split(':')[0];
        var digitos = Telefone.SoDigitos(usuario);
        return digitos.Length is >= 10 and <= 15 ? digitos : null;
    }

    private static string? NumeroPareado(JsonElement raiz)
    {
        // 1) JID individual explícito em qualquer lugar da árvore.
        foreach (var s in VarreduraDeJson.StringsTerminandoEm(raiz, "@s.whatsapp.net"))
        {
            if (DigitosDoJid(s) is { } digitos) return digitos;
        }

        // 2) Campos nomeados, ignorando o que for grupo.
        var candidato = VarreduraDeJson.PrimeiraString(raiz, "owner", "jid", "wid", "phone", "number", "pairedNumber");
        if (candidato is null || candidato.EndsWith("@g.us", StringComparison.OrdinalIgnoreCase)) return null;

        return DigitosDoJid(candidato);
    }

    private static string? Resumir(JsonElement raiz)
    {
        var texto = raiz.ToString();
        return texto.Length > 300 ? texto[..300] : texto;
    }

    // ───────────────────────── HTTP ─────────────────────────

    private async Task<(string BaseUrl, string Token)> CredenciaisAsync(Guid tenantId, CancellationToken ct)
    {
        var snap = await _config.GetAsync<UazapiConfig, UazapiSecrets>(tenantId, IntegrationProviders.Uazapi, ct);
        if (snap is null || !snap.Enabled || string.IsNullOrWhiteSpace(snap.Config.BaseUrl) || string.IsNullOrWhiteSpace(snap.Secrets.Token))
            throw new UazapiException(null, null, "WhatsApp não configurado nesta oficina. Preencha servidor e token em Integrações.");

        return (snap.Config.BaseUrl!.Trim(), snap.Secrets.Token!.Trim());
    }

    private Task<JsonDocument?> PostAsync(string baseUrl, string token, string rota, object corpo, CancellationToken ct) =>
        EnviarAsync(baseUrl, token, rota, HttpMethod.Post, corpo, ct);

    private Task<JsonDocument?> GetAsync(string baseUrl, string token, string rota, CancellationToken ct) =>
        EnviarAsync(baseUrl, token, rota, HttpMethod.Get, null, ct);

    private async Task<JsonDocument?> EnviarAsync(string baseUrl, string token, string rota, HttpMethod metodo, object? corpo, CancellationToken ct)
    {
        var guarda = GuardaDeUrl.Validar(baseUrl);
        if (!guarda.Ok) throw new UazapiException(400, null, guarda.Mensagem ?? "URL do servidor inválida.");

        var cliente = _http.CreateClient(HttpClientName);
        using var req = new HttpRequestMessage(metodo, $"{baseUrl.TrimEnd('/')}/{rota}");
        req.Headers.TryAddWithoutValidation("token", token);
        if (corpo is not null) req.Content = JsonContent.Create(corpo);

        HttpResponseMessage resp;
        try
        {
            resp = await cliente.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new UazapiException(null, null, "O servidor do WhatsApp não respondeu em 15 segundos.", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new UazapiException(null, null, $"Não foi possível falar com o servidor do WhatsApp: {ex.Message}", ex);
        }

        using (resp)
        {
            var texto = await resp.Content.ReadAsStringAsync(ct);

            if (!resp.IsSuccessStatusCode)
            {
                var status = (int)resp.StatusCode;
                var mensagem = status == (int)HttpStatusCode.Unauthorized
                    ? "Token inválido. Confira se é o token da INSTÂNCIA (não o token de servidor/admintoken)."
                    : $"O servidor do WhatsApp respondeu {status}.";
                _log.LogWarning("uazapi {Rota} respondeu {Status}.", rota, status);
                throw new UazapiException(status, texto, mensagem);
            }

            if (string.IsNullOrWhiteSpace(texto)) return null;
            try { return JsonDocument.Parse(texto); }
            catch (JsonException) { return null; }
        }
    }
}
