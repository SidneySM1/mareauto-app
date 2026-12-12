using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Services.Messaging;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Meta;

/// <summary>
/// Leitura do webhook de entrada da <b>WhatsApp Cloud API</b> (Meta) — o formato que convive com o
/// da uazapi (<see cref="InboundWebhookService"/>) sem substituí-lo.
///
/// Três coisas são diferentes da uazapi e mandam no desenho deste arquivo:
/// <list type="number">
///   <item><b>O envelope é fixo e aninhado</b>: <c>entry[].changes[].value</c>, com
///     <c>messages[]</c> (mensagem de cliente) e/ou <c>statuses[]</c> (entrega/leitura/falha da
///     mensagem que a oficina mandou). Um POST pode trazer vários de cada, ou só status.</item>
///   <item><b>O conteúdo pode não ser texto digitado.</b> Em template com resposta rápida o toque
///     chega em <c>messages[].button.payload</c>; em mensagem interativa, em
///     <c>messages[].interactive.button_reply.id</c>. Na Cloud API o <b>rótulo</b> do botão e o
///     <b>payload</b> são coisas separadas: o botão diz "Aprovar tudo" e entrega <c>APROVO</c> ao
///     backend (docs/meta-templates.md §6.4). É o que permite ler botão sem relaxar
///     <see cref="InboundWebhookService.PalavrasDeAprovacao"/> — onde <c>SIM</c> ficou de fora de
///     propósito.</item>
///   <item><b>O corpo é ASSINADO</b> (<c>X-Hub-Signature-256</c>). Webhook sem conferência é porta
///     aberta: quem descobrisse a URL aprovaria orçamento de cliente alheio. Ver
///     <see cref="AssinaturaConfere(string?, ReadOnlySpan{byte}, string?)"/>.</item>
/// </list>
/// </summary>
public static class WebhookDaMeta
{
    /// <summary>Header da assinatura do corpo (HMAC-SHA256 com o <b>app secret</b> do app da Meta).</summary>
    public const string HeaderDaAssinatura = "X-Hub-Signature-256";

    /// <summary>A Meta prefixa a assinatura com o algoritmo: <c>sha256=&lt;hex&gt;</c>.</summary>
    public const string PrefixoDaAssinatura = "sha256=";

    /// <summary><c>hub.mode</c> da verificação da URL (GET).</summary>
    public const string ModoDaVerificacao = "subscribe";

    /// <summary>Uma mensagem de cliente, já reduzida ao que este sistema usa.</summary>
    /// <param name="Numero">Quem mandou (<c>messages[].from</c>, dígitos com DDI).</param>
    /// <param name="Conteudo">Texto digitado OU o payload do botão — o mesmo campo, de propósito.</param>
    /// <param name="Tipo"><c>text</c>, <c>button</c>, <c>interactive</c>, <c>image</c>…</param>
    /// <param name="MessageId"><c>wamid.…</c>, o id da Meta.</param>
    /// <param name="Quando">Carimbo da Meta já em UTC.</param>
    public sealed record MensagemDaMeta(string? Numero, string? Conteudo, string? Tipo, string? MessageId, DateTime? Quando);

    /// <summary>
    /// Um aviso de entrega/leitura/falha da mensagem que a OFICINA mandou. O <c>id</c> da Meta é o
    /// mesmo valor que o envio guarda em <c>OutboxMessage.ProviderMessageId</c>.
    /// </summary>
    public sealed record StatusDaMeta(string? ProviderMessageId, string? Situacao, string? Destino, DateTime? Quando, string? Erro);

    /// <summary>O POST inteiro, achatado: o que se faz com ele não depende do aninhamento.</summary>
    public sealed record Leitura(
        IReadOnlyList<MensagemDaMeta> Mensagens,
        IReadOnlyList<StatusDaMeta> Status,
        string? PhoneNumberId)
    {
        public static readonly Leitura Vazia = new([], [], null);
    }

    /// <summary>
    /// Onde a Meta pode ter posto o conteúdo de uma mensagem, na ordem em que se procura. O
    /// <c>payload</c> vem ANTES do rótulo: é ele que o backend reconhece como palavra. Mesmo estilo
    /// do <c>CaminhosDoTexto</c> da uazapi — tolerante, porque o tipo da mensagem pode ser novo.
    /// </summary>
    private static readonly string[] CaminhosDoConteudo =
    [
        "text.body",
        "button.payload",
        "interactive.button_reply.id",
        "interactive.list_reply.id",
        // Rótulos, só como última tentativa: se o payload faltar, o rótulo pelo menos vira
        // histórico ("Aprovar tudo" não casa com APROVO, então nada é aprovado por engano).
        "button.text",
        "interactive.button_reply.title",
        "interactive.list_reply.title",
        "caption",
    ];

    /// <summary>Lê o POST da Meta. Corpo que não é JSON, ou sem o envelope esperado, devolve <see cref="Leitura.Vazia"/>.</summary>
    public static Leitura Ler(string? corpoCru)
    {
        if (string.IsNullOrWhiteSpace(corpoCru)) return Leitura.Vazia;

        JsonDocument doc;
        try { doc = JsonDocument.Parse(corpoCru); }
        catch (JsonException) { return Leitura.Vazia; }

        using (doc)
        {
            var raiz = doc.RootElement;
            if (raiz.ValueKind != JsonValueKind.Object) return Leitura.Vazia;
            if (!raiz.TryGetProperty("entry", out var entradas) || entradas.ValueKind != JsonValueKind.Array)
                return Leitura.Vazia;

            var mensagens = new List<MensagemDaMeta>();
            var status = new List<StatusDaMeta>();
            string? phoneNumberId = null;

            foreach (var entrada in entradas.EnumerateArray())
            {
                if (entrada.ValueKind != JsonValueKind.Object) continue;
                if (!entrada.TryGetProperty("changes", out var mudancas) || mudancas.ValueKind != JsonValueKind.Array)
                    continue;

                foreach (var mudanca in mudancas.EnumerateArray())
                {
                    if (mudanca.ValueKind != JsonValueKind.Object) continue;
                    if (!mudanca.TryGetProperty("value", out var valor) || valor.ValueKind != JsonValueKind.Object)
                        continue;

                    phoneNumberId ??= Texto(valor, "metadata.phone_number_id");

                    if (valor.TryGetProperty("messages", out var lista) && lista.ValueKind == JsonValueKind.Array)
                        foreach (var m in lista.EnumerateArray())
                            if (LerMensagem(m) is { } mensagem) mensagens.Add(mensagem);

                    if (valor.TryGetProperty("statuses", out var listaDeStatus) && listaDeStatus.ValueKind == JsonValueKind.Array)
                        foreach (var s in listaDeStatus.EnumerateArray())
                            if (LerStatus(s) is { } situacao) status.Add(situacao);
                }
            }

            return new Leitura(mensagens, status, phoneNumberId);
        }
    }

    private static MensagemDaMeta? LerMensagem(JsonElement m)
    {
        if (m.ValueKind != JsonValueKind.Object) return null;

        // Mensagem sem número nem conteúdo ainda volta: o InboundWebhookService grava o BRUTO antes
        // de interpretar (a regra de ouro nº 1 dele), e nada se perde.
        return new MensagemDaMeta(
            Texto(m, "from"),
            Primeiro(m, CaminhosDoConteudo),
            Texto(m, "type"),
            Texto(m, "id"),
            Momento(Texto(m, "timestamp")));
    }

    private static StatusDaMeta? LerStatus(JsonElement s)
    {
        if (s.ValueKind != JsonValueKind.Object) return null;

        string? erro = null;
        if (s.TryGetProperty("errors", out var erros) && erros.ValueKind == JsonValueKind.Array)
            foreach (var e in erros.EnumerateArray())
            {
                erro = Primeiro(e, ["title", "message", "error_data.details", "code"]);
                if (erro is not null) break;
            }

        return new StatusDaMeta(Texto(s, "id"), Texto(s, "status"), Texto(s, "recipient_id"),
            Momento(Texto(s, "timestamp")), erro);
    }

    /// <summary>Carimbo da Meta: segundos do Unix, em STRING (<c>"1765000000"</c>).</summary>
    private static DateTime? Momento(string? timestamp) =>
        long.TryParse(timestamp, out var segundos) && segundos > 0
            ? DateTimeOffset.FromUnixTimeSeconds(segundos).UtcDateTime
            : null;

    // ───────────────────────── assinatura do corpo ─────────────────────────

    /// <summary>
    /// Confere <c>X-Hub-Signature-256: sha256=&lt;hex&gt;</c> contra HMAC-SHA256(app secret, corpo CRU).
    ///
    /// Duas decisões que não são detalhe:
    /// <list type="bullet">
    ///   <item><b>sem app secret, nada passa.</b> Tratar "não configurado" como "não precisa
    ///     conferir" transformaria a rota anônima num aprovador de orçamento para qualquer um que
    ///     descobrisse a URL.</item>
    ///   <item><b>comparação em tempo constante</b>, e sobre os BYTES que chegaram: desserializar e
    ///     reserializar o corpo muda um byte e invalida a conferência — por isso a assinatura é
    ///     sobre <c>byte[]</c>, nunca sobre objeto.</item>
    /// </list>
    /// </summary>
    public static bool AssinaturaConfere(string? header, ReadOnlySpan<byte> corpoCru, string? appSecret)
    {
        if (string.IsNullOrWhiteSpace(appSecret)) return false;
        if (string.IsNullOrWhiteSpace(header)) return false;

        var hex = header.Trim();
        if (hex.StartsWith(PrefixoDaAssinatura, StringComparison.OrdinalIgnoreCase))
            hex = hex[PrefixoDaAssinatura.Length..];

        byte[] recebido;
        try { recebido = Convert.FromHexString(hex); }
        catch (FormatException) { return false; }

        var esperado = HMACSHA256.HashData(Encoding.UTF8.GetBytes(appSecret), corpoCru);
        return CryptographicOperations.FixedTimeEquals(esperado, recebido);
    }

    /// <inheritdoc cref="AssinaturaConfere(string?, ReadOnlySpan{byte}, string?)"/>
    public static bool AssinaturaConfere(string? header, string? corpoCru, string? appSecret) =>
        AssinaturaConfere(header, Encoding.UTF8.GetBytes(corpoCru ?? string.Empty), appSecret);

    /// <summary>
    /// O valor que a Meta mandaria para este corpo. Existe para o teste poder assinar de verdade (e
    /// para quem for depurar conferir à mão) — nada no fluxo de produção assina corpo de entrada.
    /// </summary>
    public static string Assinar(ReadOnlySpan<byte> corpoCru, string appSecret) =>
        PrefixoDaAssinatura + Convert.ToHexStringLower(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(appSecret), corpoCru));

    /// <inheritdoc cref="Assinar(ReadOnlySpan{byte}, string)"/>
    public static string Assinar(string? corpoCru, string appSecret) =>
        Assinar(Encoding.UTF8.GetBytes(corpoCru ?? string.Empty), appSecret);

    // ───────────────────────── verificação da URL (GET) ─────────────────────────

    /// <summary>
    /// Verificação da URL do webhook: a Meta chama
    /// <c>GET ?hub.mode=subscribe&amp;hub.verify_token=…&amp;hub.challenge=…</c> e espera o
    /// <c>challenge</c> de volta em TEXTO PURO. Devolve <c>null</c> quando o token não casa — e aí a
    /// rota responde 403, não o challenge: entregar o desafio a quem não sabe o token deixaria
    /// qualquer um assinar o webhook desta oficina no app dele.
    /// </summary>
    public static string? DesafioDaVerificacao(string? mode, string? token, string? challenge, string? verifyTokenEsperado)
    {
        if (!string.Equals(mode?.Trim(), ModoDaVerificacao, StringComparison.OrdinalIgnoreCase)) return null;
        if (string.IsNullOrWhiteSpace(verifyTokenEsperado) || string.IsNullOrWhiteSpace(token)) return null;
        if (string.IsNullOrWhiteSpace(challenge)) return null;

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(token.Trim()), Encoding.UTF8.GetBytes(verifyTokenEsperado.Trim()))
            ? challenge
            : null;
    }

    // ───────────────────────── credenciais da integração ─────────────────────────

    /// <summary>
    /// O que este arquivo precisa da linha de integração <c>meta</c>: o <b>app secret</b> (assina o
    /// corpo) e o <b>verify token</b> (verificação da URL).
    ///
    /// É um tipo PRÓPRIO, e não o <c>MetaSecrets</c> da tela de Integrações, por um motivo prático:
    /// o leitor desserializa JSON ignorando campo desconhecido e sem olhar caso, então este tipo lê
    /// a mesma linha do banco esteja o campo no lado secreto ou no lado de config — e este arquivo
    /// não fica travado na forma exata que as classes daquele módulo vierem a ter.
    /// </summary>
    public sealed class CredenciaisDaMeta
    {
        /// <summary>Casa com <c>MetaSecrets.AppSecret</c>.</summary>
        public string? AppSecret { get; set; }

        /// <summary>
        /// Nome do campo na tela de Integrações e no <c>PUT /api/integracoes/meta</c>
        /// (<c>META_SEGREDOS</c> no front). É o valor que a pessoa escolhe e repete no painel da
        /// Meta.
        /// </summary>
        public string? WebhookVerifyToken { get; set; }

        /// <summary>Apelido aceito do mesmo valor, para quem o gravar com o nome curto.</summary>
        public string? VerifyToken { get; set; }

        /// <summary>O token de verificação, de qualquer um dos dois nomes.</summary>
        public string? TokenDeVerificacao =>
            string.IsNullOrWhiteSpace(WebhookVerifyToken) ? VerifyToken : WebhookVerifyToken;

        public bool TemAppSecret => !string.IsNullOrWhiteSpace(AppSecret);
    }

    /// <summary>
    /// Lê as credenciais da integração <c>meta</c> do tenant. <c>Habilitado</c> é informativo: uma
    /// mensagem que chegou ASSINADA é processada mesmo com o card desligado — o cliente já
    /// respondeu, e perder um APROVO porque alguém desmarcou uma caixa é pior que o contrário.
    /// </summary>
    public static async Task<(CredenciaisDaMeta Credenciais, bool Habilitado)> CredenciaisAsync(
        IIntegrationSettingsReader leitor, Guid tenantId, CancellationToken ct)
    {
        var snap = await leitor.GetAsync<CredenciaisDaMeta, CredenciaisDaMeta>(
            tenantId, IntegrationProviders.Meta, ct);

        if (snap is null) return (new CredenciaisDaMeta(), false);

        return (new CredenciaisDaMeta
        {
            AppSecret = NaoVazio(snap.Secrets.AppSecret) ?? NaoVazio(snap.Config.AppSecret),
            WebhookVerifyToken =
                NaoVazio(snap.Secrets.WebhookVerifyToken) ?? NaoVazio(snap.Secrets.VerifyToken) ??
                NaoVazio(snap.Config.WebhookVerifyToken) ?? NaoVazio(snap.Config.VerifyToken),
        }, snap.Enabled);
    }

    private static string? NaoVazio(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

    // ───────────────────────── leitura de caminhos ─────────────────────────

    private static string? Texto(JsonElement raiz, string caminho) => Primeiro(raiz, [caminho]);

    /// <summary>Primeiro caminho que existe e tem valor escalar — mesmo mecanismo da varredura da uazapi.</summary>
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
}

/// <summary>
/// Junta as duas metades: confere a assinatura e, só então, entrega cada mensagem ao
/// <see cref="InboundWebhookService"/> — o MESMO caminho da uazapi, de forma que o payload de um
/// botão valha exatamente como a palavra digitada (APROVO aprova; SIM continua não aprovando).
///
/// Mora aqui, e não dentro do endpoint, para o teste poder provar "assinatura errada não processa
/// NADA" sem subir servidor HTTP.
/// </summary>
public static class RecepcaoDaMeta
{
    public sealed record Resultado(
        bool AssinaturaOk,
        int Mensagens,
        int Status,
        IReadOnlyList<InboundWebhookService.Resultado> Processadas)
    {
        /// <summary>Assinatura que não casou: nada foi lido, nada foi gravado.</summary>
        public static readonly Resultado Recusado = new(false, 0, 0, []);
    }

    public static async Task<Resultado> ReceberAsync(InboundWebhookService servico, Tenant tenant,
        string? headerAssinatura, byte[] corpoCru, string? appSecret, ILogger? log, CancellationToken ct)
    {
        if (!WebhookDaMeta.AssinaturaConfere(headerAssinatura, corpoCru, appSecret))
        {
            log?.LogWarning("Webhook da Meta recusado (assinatura não confere): nada foi processado. Tenant {Tenant}.",
                tenant.Id);
            return Resultado.Recusado;
        }

        var texto = Encoding.UTF8.GetString(corpoCru);
        var leitura = WebhookDaMeta.Ler(texto);

        var processadas = new List<InboundWebhookService.Resultado>(leitura.Mensagens.Count);
        foreach (var mensagem in leitura.Mensagens)
            processadas.Add(await servico.ProcessarMensagemAsync(tenant, mensagem.Numero, mensagem.Conteudo, texto, ct));

        // `statuses` é lido e registrado, mas NÃO dá baixa na fila de saída: ver a nota de escopo em
        // MetaWebhookEndpoints. Corpo que traz só status, portanto, não quebra nem processa nada.
        if (log is not null)
            foreach (var s in leitura.Status)
                log.LogInformation("Meta: status {Situacao} da mensagem {Id}{Erro}.", s.Situacao, s.ProviderMessageId,
                    s.Erro is null ? string.Empty : $" — {s.Erro}");

        return new Resultado(true, leitura.Mensagens.Count, leitura.Status.Count, processadas);
    }
}
