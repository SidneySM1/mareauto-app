using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Integrations;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Payments;

/// <summary>
/// PIX pelo Stripe (INTEGRACOES §7.3). Uma chamada só: <c>POST /v1/payment_intents</c> com
/// <c>confirm=true</c> e <c>payment_method_data[type]=pix</c>. O BR Code vem na mesma resposta, em
/// <c>next_action.pix_display_qr_code.data</c> — criar e confirmar separado daria duas chamadas e um
/// estado intermediário ("intent criada, sem QR") que não serve a ninguém no balcão.
///
/// Dois detalhes do Stripe que mudam o código:
/// <list type="bullet">
///   <item><b>centavos.</b> <c>amount</c> é inteiro na menor unidade: R$ 189,90 → 18990. Mandar
///     189.90 cobraria R$ 1,89.</item>
///   <item><b>form-urlencoded, não JSON.</b> A API é de formulário, com colchetes para objeto
///     (<c>payment_method_data[type]</c>) — mandar JSON devolve 400.</item>
/// </list>
///
/// O webhook é ASSINADO: header <c>Stripe-Signature: t=…,v1=…</c>, onde v1 é
/// HMAC-SHA256("{t}.{corpo}") com o segredo <c>whsec_…</c> do endpoint. A verificação usa o corpo
/// CRU — qualquer reserialização muda um byte e invalida a assinatura. Também há janela de tempo
/// (5 min) contra reenvio de um webhook antigo capturado.
/// </summary>
public sealed class StripePixChargeProvider : IPixChargeProvider
{
    public const string HttpClientName = "stripe";
    public const string BaseUrl = "https://api.stripe.com/v1";
    public const string HeaderDaAssinatura = "Stripe-Signature";

    /// <summary>Tolerância do carimbo de tempo da assinatura (recomendação do Stripe).</summary>
    public static readonly TimeSpan JanelaDaAssinatura = TimeSpan.FromMinutes(5);

    private readonly IHttpClientFactory _http;
    private readonly IIntegrationSettingsReader _integracoes;
    private readonly ILogger<StripePixChargeProvider> _log;

    public StripePixChargeProvider(IHttpClientFactory http, IIntegrationSettingsReader integracoes,
        ILogger<StripePixChargeProvider> log)
    {
        _http = http;
        _integracoes = integracoes;
        _log = log;
    }

    public PixProvider Provider => PixProvider.Stripe;

    public bool IsConfigured(Guid tenantId) => _integracoes.IsConfigured(tenantId, IntegrationProviders.Pix);

    public async Task<ResultadoDaCobranca> CriarAsync(Guid tenantId, PedidoDeCobranca pedido, CancellationToken ct)
    {
        var (cfg, sec) = await LerAsync(tenantId, ct);
        if (cfg is null || string.IsNullOrWhiteSpace(sec?.StripeSecretKey))
            return ResultadoDaCobranca.Falha("O Stripe não está configurado nesta oficina.");

        var centavos = (long)decimal.Round(pedido.Valor * 100m, 0, MidpointRounding.AwayFromZero);
        if (centavos <= 0) return ResultadoDaCobranca.Falha("Valor inválido para cobrança.");

        var campos = new List<KeyValuePair<string, string>>
        {
            new("amount", centavos.ToString(CultureInfo.InvariantCulture)),
            new("currency", "brl"),
            new("payment_method_types[]", "pix"),
            new("payment_method_data[type]", "pix"),
            new("confirm", "true"),
            new("description", Cortar(pedido.Descricao, 350)),
            new("metadata[referencia]", Cortar(pedido.Referencia, 60)),
        };

        if (pedido.ExpiraEm is { } expira)
        {
            var segundos = (long)Math.Max(60, (expira - DateTime.UtcNow).TotalSeconds);
            campos.Add(new KeyValuePair<string, string>(
                "payment_method_options[pix][expires_after_seconds]", segundos.ToString(CultureInfo.InvariantCulture)));
        }

        try
        {
            using var pedidoHttp = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/payment_intents")
            {
                Content = new FormUrlEncodedContent(campos),
            };
            pedidoHttp.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", sec.StripeSecretKey!.Trim());
            // Chave de idempotência pela referência: dois cliques no botão criam UMA intent.
            pedidoHttp.Headers.TryAddWithoutValidation("Idempotency-Key", $"mare-{tenantId:N}-{pedido.Referencia}-{centavos}");

            using var resposta = await _http.CreateClient(HttpClientName).SendAsync(pedidoHttp, ct);
            var texto = await resposta.Content.ReadAsStringAsync(ct);

            if (!resposta.IsSuccessStatusCode)
            {
                _log.LogWarning("Stripe recusou a cobrança ({Status}): {Corpo}", (int)resposta.StatusCode, Cortar(texto, 400));
                return ResultadoDaCobranca.Falha(ErroLegivel(texto, resposta.StatusCode));
            }

            var intent = JsonNode.Parse(texto)?.AsObject();
            var id = intent?["id"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(id))
                return ResultadoDaCobranca.Falha("O Stripe respondeu sem o id da cobrança.");

            var qr = intent?["next_action"]?["pix_display_qr_code"];
            var expiraEm = qr?["expires_at"] is { } exp && long.TryParse(exp.ToString(), out var unix)
                ? DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime
                : pedido.ExpiraEm;

            return new ResultadoDaCobranca(
                ProviderChargeId: id,
                CopiaECola: qr?["data"]?.GetValue<string>(),
                QrImageBase64: null, // O Stripe dá URL de imagem, não base64: o QR é desenhado do BR Code.
                TxId: Cortar(pedido.Referencia, 40),
                ExpiraEm: expiraEm,
                StatusCru: intent?["status"]?.GetValue<string>());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogWarning(ex, "Stripe indisponível ao criar cobrança do tenant {TenantId}.", tenantId);
            return ResultadoDaCobranca.Falha("O Stripe não respondeu agora. Receba de outra forma ou tente novamente.");
        }
    }

    public async Task<SituacaoDaCobranca?> ConsultarAsync(Guid tenantId, string providerChargeId, CancellationToken ct)
    {
        var (cfg, sec) = await LerAsync(tenantId, ct);
        if (cfg is null || string.IsNullOrWhiteSpace(sec?.StripeSecretKey)) return null;

        try
        {
            using var pedido = new HttpRequestMessage(HttpMethod.Get,
                $"{BaseUrl}/payment_intents/{Uri.EscapeDataString(providerChargeId)}");
            pedido.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", sec.StripeSecretKey!.Trim());

            using var resposta = await _http.CreateClient(HttpClientName).SendAsync(pedido, ct);
            if (!resposta.IsSuccessStatusCode) return null;

            var intent = JsonNode.Parse(await resposta.Content.ReadAsStringAsync(ct))?.AsObject();
            return intent is null ? null : Traduzir(intent);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogWarning(ex, "Stripe indisponível ao consultar a intent {Intent}.", providerChargeId);
            return null;
        }
    }

    public async Task<EventoDeCobranca?> LerWebhook(Guid tenantId, string corpo,
        IReadOnlyDictionary<string, string> headers, CancellationToken ct)
    {
        var (_, sec) = await LerAsync(tenantId, ct);
        var segredo = sec?.StripeWebhookSecret?.Trim();
        if (string.IsNullOrWhiteSpace(segredo))
        {
            _log.LogWarning("Webhook do Stripe recusado: o tenant {TenantId} não configurou o segredo.", tenantId);
            return null;
        }

        headers.TryGetValue(HeaderDaAssinatura, out var assinatura);
        if (!AssinaturaConfere(corpo, assinatura, segredo, DateTime.UtcNow))
        {
            _log.LogWarning("Webhook do Stripe recusado: assinatura inválida (tenant {TenantId}).", tenantId);
            return null;
        }

        try
        {
            var evento = JsonNode.Parse(corpo)?.AsObject();
            var tipo = evento?["type"]?.GetValue<string>();
            var intent = evento?["data"]?["object"]?.AsObject();
            var id = intent?["id"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(id)) return null;

            // O Stripe manda dezenas de tipos de evento no mesmo endpoint. Só a intent interessa;
            // o resto é ignorado em silêncio (devolver erro faria o Stripe repetir por horas).
            if (tipo is null || !tipo.StartsWith("payment_intent.", StringComparison.Ordinal)) return null;

            return new EventoDeCobranca(id, Traduzir(intent!, tipo));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogWarning(ex, "Webhook do Stripe com corpo ilegível.");
            return null;
        }
    }

    /// <summary>
    /// Confere <c>t=…,v1=…</c> como manda o Stripe: HMAC-SHA256 de <c>"{t}.{corpo}"</c>, comparação em
    /// tempo fixo e carimbo dentro da janela. Pública porque é o que os testes medem.
    /// </summary>
    public static bool AssinaturaConfere(string corpo, string? cabecalho, string segredo, DateTime agora)
    {
        if (string.IsNullOrWhiteSpace(cabecalho)) return false;

        string? carimbo = null;
        var assinaturas = new List<string>();

        foreach (var parte in cabecalho.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var igual = parte.IndexOf('=');
            if (igual <= 0) continue;
            var chave = parte[..igual];
            var valor = parte[(igual + 1)..];
            if (chave == "t") carimbo = valor;
            else if (chave == "v1") assinaturas.Add(valor);
        }

        if (carimbo is null || assinaturas.Count == 0) return false;
        if (!long.TryParse(carimbo, out var unix)) return false;

        var quando = DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime;
        if (Math.Abs((agora - quando).TotalSeconds) > JanelaDaAssinatura.TotalSeconds) return false;

        var esperado = Convert.ToHexStringLower(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(segredo), Encoding.UTF8.GetBytes($"{carimbo}.{corpo}")));

        return assinaturas.Any(a => CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(a.Trim().ToLowerInvariant()), Encoding.UTF8.GetBytes(esperado)));
    }

    // ───────────────────────── Interno ─────────────────────────

    private async Task<(PixConfig? Config, PixSecrets? Segredos)> LerAsync(Guid tenantId, CancellationToken ct)
    {
        var snap = await _integracoes.GetAsync<PixConfig, PixSecrets>(tenantId, IntegrationProviders.Pix, ct);
        if (snap is null || !snap.Enabled) return (null, null);
        if (!"stripe".Equals(snap.Config.Provedor?.Trim(), StringComparison.OrdinalIgnoreCase)) return (null, null);
        return (snap.Config, snap.Secrets);
    }

    /// <summary>
    /// Status da PaymentIntent → o nosso. <c>requires_action</c> é o estado normal de um PIX esperando
    /// pagamento; <c>succeeded</c> é pago; <c>canceled</c> inclui expiração do QR.
    /// </summary>
    private static SituacaoDaCobranca Traduzir(JsonObject intent, string? tipoDoEvento = null)
    {
        var cru = intent["status"]?.GetValue<string>();
        var status = (cru ?? string.Empty) switch
        {
            "succeeded" => PaymentChargeStatus.Paid,
            "canceled" => PaymentChargeStatus.Cancelled,
            "requires_payment_method" when tipoDoEvento == "payment_intent.payment_failed" => PaymentChargeStatus.Failed,
            _ => PaymentChargeStatus.Pending,
        };

        DateTime? pagoEm = null;
        if (status == PaymentChargeStatus.Paid)
            pagoEm = intent["created"] is { } criado && long.TryParse(criado.ToString(), out var unix)
                ? DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime
                : DateTime.UtcNow;

        decimal? valor = null;
        if (intent["amount_received"] is { } recebido && long.TryParse(recebido.ToString(), out var centavos) && centavos > 0)
            valor = centavos / 100m;

        return new SituacaoDaCobranca(status, cru, pagoEm, valor);
    }

    private static string ErroLegivel(string corpo, System.Net.HttpStatusCode status)
    {
        try
        {
            var mensagem = JsonNode.Parse(corpo)?["error"]?["message"]?.GetValue<string>();
            if (!string.IsNullOrWhiteSpace(mensagem)) return $"O Stripe recusou: {mensagem}";
        }
        catch (JsonException)
        {
            // Corpo não-JSON: cai na mensagem genérica.
        }

        return status == System.Net.HttpStatusCode.Unauthorized
            ? "A chave secreta do Stripe foi recusada. Confira em Integrações › PIX."
            : $"O Stripe recusou a cobrança (HTTP {(int)status}).";
    }

    private static string Cortar(string valor, int max) => valor.Length <= max ? valor : valor[..max];
}
