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
/// Cobrança pelo Stripe (INTEGRACOES §7.3): <b>PIX, cartão de crédito (com parcelas) e boleto</b>.
///
/// <b>Dois caminhos, de propósito</b>, porque os dois cenários da oficina são diferentes:
/// <list type="bullet">
///   <item><b>PIX</b> → <c>PaymentIntent</c> confirmado na hora com <c>payment_method_data[type]=pix</c>.
///     O BR Code volta na MESMA resposta e a recepção mostra o QR na tela do balcão. Mandar o cliente
///     para uma página hospedada só para ler um QR que já temos seria um passo a mais com o cliente
///     esperando na frente.</item>
///   <item><b>cartão, boleto ou "o cliente escolhe"</b> → <c>Checkout Session</c>, uma página do
///     Stripe com os meios habilitados. É o que se manda por WhatsApp, e é o único lugar onde número
///     de cartão é digitado — nem o nosso backend nem o nosso front tocam nisso (PCI-DSS).</item>
/// </list>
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
public sealed class StripeChargeProvider : IPaymentChargeProvider
{
    public const string HttpClientName = "stripe";
    public const string BaseUrl = "https://api.stripe.com/v1";
    public const string HeaderDaAssinatura = "Stripe-Signature";

    /// <summary>Tolerância do carimbo de tempo da assinatura (recomendação do Stripe).</summary>
    public static readonly TimeSpan JanelaDaAssinatura = TimeSpan.FromMinutes(5);

    /// <summary>Dias para o boleto do Stripe vencer (o padrão dele é 3).</summary>
    public const int DiasDeBoleto = 3;

    private readonly IHttpClientFactory _http;
    private readonly IIntegrationSettingsReader _integracoes;
    private readonly ILogger<StripeChargeProvider> _log;

    public StripeChargeProvider(IHttpClientFactory http, IIntegrationSettingsReader integracoes,
        ILogger<StripeChargeProvider> log)
    {
        _http = http;
        _integracoes = integracoes;
        _log = log;
    }

    public PaymentProvider Provider => PaymentProvider.Stripe;

    public bool IsConfigured(Guid tenantId) => _integracoes.IsConfigured(tenantId, IntegrationProviders.Pix);

    /// <summary>PIX, cartão e boleto; e página própria quando o cliente escolhe.</summary>
    public bool Suporta(PaymentMethod? metodo) => MeiosDeCobranca.EhCobravel(metodo);

    public async Task<ResultadoDaCobranca> CriarAsync(Guid tenantId, PedidoDeCobranca pedido, CancellationToken ct)
    {
        var (cfg, sec) = await LerAsync(tenantId, ct);
        if (cfg is null || string.IsNullOrWhiteSpace(sec?.StripeSecretKey))
            return ResultadoDaCobranca.Falha("O Stripe não está configurado nesta oficina.");

        var centavos = (long)decimal.Round(pedido.Valor * 100m, 0, MidpointRounding.AwayFromZero);
        if (centavos <= 0) return ResultadoDaCobranca.Falha("Valor inválido para cobrança.");

        try
        {
            return pedido.Metodo == PaymentMethod.Pix
                ? await PixNoBalcaoAsync(sec.StripeSecretKey!, tenantId, pedido, centavos, ct)
                : await PaginaDeCheckoutAsync(sec.StripeSecretKey!, cfg, tenantId, pedido, centavos, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogWarning(ex, "Stripe indisponível ao criar cobrança do tenant {TenantId}.", tenantId);
            return ResultadoDaCobranca.Falha("O Stripe não respondeu agora. Receba de outra forma ou tente novamente.");
        }
    }

    /// <summary>
    /// PIX: <c>PaymentIntent</c> criado e confirmado numa chamada. O BR Code vem em
    /// <c>next_action.pix_display_qr_code.data</c> — criar e confirmar separado daria duas chamadas e
    /// um estado intermediário ("intent criada, sem QR") que não serve a ninguém no balcão.
    /// </summary>
    private async Task<ResultadoDaCobranca> PixNoBalcaoAsync(string chave, Guid tenantId, PedidoDeCobranca pedido,
        long centavos, CancellationToken ct)
    {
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

        var (intent, erro) = await ChamarAsync(chave, "payment_intents", campos, pedido, centavos, ct);
        if (erro is not null) return ResultadoDaCobranca.Falha(erro);

        var id = intent?["id"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(id)) return ResultadoDaCobranca.Falha("O Stripe respondeu sem o id da cobrança.");

        var qr = intent?["next_action"]?["pix_display_qr_code"];
        var expiraEm = qr?["expires_at"] is { } exp && long.TryParse(exp.ToString(), out var unix)
            ? DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime
            : pedido.ExpiraEm;

        return new ResultadoDaCobranca(
            ProviderChargeId: id,
            CopiaECola: qr?["data"]?.GetValue<string>(),
            // O Stripe dá URL de imagem, não base64: o QR é desenhado do BR Code pelo nosso front.
            QrImageBase64: null,
            CheckoutUrl: qr?["hosted_instructions_url"]?.GetValue<string>(),
            TxId: Cortar(pedido.Referencia, 40),
            ExpiraEm: expiraEm,
            StatusCru: intent?["status"]?.GetValue<string>());
    }

    /// <summary>
    /// Cartão, boleto ou escolha do cliente: <c>Checkout Session</c>. Devolve a URL hospedada, que é
    /// o que vai por WhatsApp. O id guardado é o da SESSÃO (<c>cs_…</c>), e é por ele que a consulta
    /// e o webhook encontram a cobrança.
    /// </summary>
    private async Task<ResultadoDaCobranca> PaginaDeCheckoutAsync(string chave, PixConfig cfg, Guid tenantId,
        PedidoDeCobranca pedido, long centavos, CancellationToken ct)
    {
        var meios = MeiosDaSessao(pedido.Metodo, cfg);
        if (meios.Count == 0)
            return ResultadoDaCobranca.Falha("Nenhum meio de pagamento habilitado em Integrações › Pagamentos online.");

        var retorno = string.IsNullOrWhiteSpace(pedido.UrlDeRetorno)
            // O Stripe EXIGE success_url. Sem link público da OS, volta para a página do Stripe.
            ? "https://stripe.com"
            : pedido.UrlDeRetorno!;

        var campos = new List<KeyValuePair<string, string>>
        {
            new("mode", "payment"),
            new("success_url", retorno),
            new("cancel_url", retorno),
            new("line_items[0][quantity]", "1"),
            new("line_items[0][price_data][currency]", "brl"),
            new("line_items[0][price_data][unit_amount]", centavos.ToString(CultureInfo.InvariantCulture)),
            new("line_items[0][price_data][product_data][name]", Cortar(pedido.Descricao, 250)),
            new("payment_intent_data[metadata][referencia]", Cortar(pedido.Referencia, 60)),
            new("metadata[referencia]", Cortar(pedido.Referencia, 60)),
        };

        foreach (var meio in meios) campos.Add(new KeyValuePair<string, string>("payment_method_types[]", meio));

        if (!string.IsNullOrWhiteSpace(pedido.EmailDoCliente))
            campos.Add(new KeyValuePair<string, string>("customer_email", pedido.EmailDoCliente!.Trim()));

        // Parcelamento no cartão brasileiro: o Stripe só oferece quando habilitado na sessão, e as
        // opções de parcela são calculadas por ele a partir do valor e da bandeira.
        if (meios.Contains("card") && pedido.Parcelas > 1)
            campos.Add(new KeyValuePair<string, string>("payment_method_options[card][installments][enabled]", "true"));

        if (meios.Contains("boleto"))
            campos.Add(new KeyValuePair<string, string>(
                "payment_method_options[boleto][expires_after_days]", DiasDeBoleto.ToString(CultureInfo.InvariantCulture)));

        var (sessao, erro) = await ChamarAsync(chave, "checkout/sessions", campos, pedido, centavos, ct);
        if (erro is not null) return ResultadoDaCobranca.Falha(erro);

        var id = sessao?["id"]?.GetValue<string>();
        var url = sessao?["url"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(url))
            return ResultadoDaCobranca.Falha("O Stripe respondeu sem o link de pagamento.");

        var expira = sessao?["expires_at"] is { } exp && long.TryParse(exp.ToString(), out var unix)
            ? DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime
            : (DateTime?)null;

        return new ResultadoDaCobranca(
            ProviderChargeId: id,
            CheckoutUrl: url,
            TxId: Cortar(pedido.Referencia, 40),
            ExpiraEm: expira,
            StatusCru: sessao?["payment_status"]?.GetValue<string>() ?? sessao?["status"]?.GetValue<string>());
    }

    public async Task<SituacaoDaCobranca?> ConsultarAsync(Guid tenantId, string providerChargeId, CancellationToken ct)
    {
        var (cfg, sec) = await LerAsync(tenantId, ct);
        if (cfg is null || string.IsNullOrWhiteSpace(sec?.StripeSecretKey)) return null;

        // O id diz qual recurso consultar: `cs_` é sessão de checkout, `pi_` é PaymentIntent.
        var rota = providerChargeId.StartsWith("cs_", StringComparison.Ordinal)
            ? $"checkout/sessions/{Uri.EscapeDataString(providerChargeId)}"
            : $"payment_intents/{Uri.EscapeDataString(providerChargeId)}";

        try
        {
            using var pedido = new HttpRequestMessage(HttpMethod.Get, $"{BaseUrl}/{rota}");
            pedido.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", sec.StripeSecretKey!.Trim());

            using var resposta = await _http.CreateClient(HttpClientName).SendAsync(pedido, ct);
            if (!resposta.IsSuccessStatusCode) return null;

            var objeto = JsonNode.Parse(await resposta.Content.ReadAsStringAsync(ct))?.AsObject();
            return objeto is null ? null : Traduzir(objeto);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogWarning(ex, "Stripe indisponível ao consultar {Cobranca}.", providerChargeId);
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
            var objeto = evento?["data"]?["object"]?.AsObject();
            var id = objeto?["id"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(id) || tipo is null) return null;

            // O Stripe manda dezenas de tipos no mesmo endpoint. Interessam a sessão de checkout
            // (cartão/boleto, inclusive os assíncronos que confirmam dias depois) e a intent do PIX.
            // O resto é ignorado em silêncio — devolver erro faria o Stripe repetir por horas.
            var relevante = tipo.StartsWith("checkout.session.", StringComparison.Ordinal)
                            || tipo.StartsWith("payment_intent.", StringComparison.Ordinal);
            if (!relevante) return null;

            return new EventoDeCobranca(id, Traduzir(objeto!, tipo));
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
    /// Quais <c>payment_method_types</c> vão na sessão. Pedido explícito manda; "cliente escolhe"
    /// abre os meios que a oficina habilitou (sem PIX: para PIX há o caminho do balcão, com QR).
    /// </summary>
    private static List<string> MeiosDaSessao(PaymentMethod? pedido, PixConfig cfg)
    {
        if (pedido == PaymentMethod.Credit) return ["card"];
        if (pedido == PaymentMethod.Boleto) return ["boleto"];

        var habilitados = cfg.Metodos ?? [];
        var meios = new List<string>();
        if (habilitados.Contains("Credit", StringComparer.OrdinalIgnoreCase)) meios.Add("card");
        if (habilitados.Contains("Boleto", StringComparer.OrdinalIgnoreCase)) meios.Add("boleto");
        if (habilitados.Contains("Pix", StringComparer.OrdinalIgnoreCase)) meios.Add("pix");
        return meios;
    }

    private async Task<(JsonObject? Objeto, string? Erro)> ChamarAsync(string chave, string rota,
        List<KeyValuePair<string, string>> campos, PedidoDeCobranca pedido, long centavos, CancellationToken ct)
    {
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/{rota}")
        {
            Content = new FormUrlEncodedContent(campos),
        };
        requisicao.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", chave.Trim());
        // Idempotência pela referência + valor + rota: dois cliques no botão criam UMA cobrança.
        requisicao.Headers.TryAddWithoutValidation(
            "Idempotency-Key", $"mare-{rota.Replace('/', '-')}-{pedido.Referencia}-{centavos}-{pedido.Metodo}");

        using var resposta = await _http.CreateClient(HttpClientName).SendAsync(requisicao, ct);
        var texto = await resposta.Content.ReadAsStringAsync(ct);

        if (!resposta.IsSuccessStatusCode)
        {
            _log.LogWarning("Stripe recusou {Rota} ({Status}): {Corpo}", rota, (int)resposta.StatusCode, Cortar(texto, 400));
            return (null, ErroLegivel(texto, resposta.StatusCode));
        }

        return (JsonNode.Parse(texto)?.AsObject(), null);
    }

    /// <summary>
    /// Situação de uma sessão de checkout OU de uma PaymentIntent → a nossa.
    ///
    /// Sessão: <c>payment_status = paid</c> é pago; <c>unpaid</c> com <c>status = expired</c> é
    /// vencido. Intent: <c>succeeded</c> é pago, <c>requires_action</c> é o estado normal de um PIX
    /// esperando pagamento, <c>canceled</c> inclui a expiração do QR.
    /// </summary>
    private static SituacaoDaCobranca Traduzir(JsonObject objeto, string? tipoDoEvento = null)
    {
        var pagamento = objeto["payment_status"]?.GetValue<string>();
        var cru = pagamento ?? objeto["status"]?.GetValue<string>();

        var status = pagamento switch
        {
            // Sessão de checkout.
            "paid" => PaymentChargeStatus.Paid,
            "no_payment_required" => PaymentChargeStatus.Paid,
            "unpaid" when objeto["status"]?.GetValue<string>() == "expired" => PaymentChargeStatus.Expired,
            "unpaid" when tipoDoEvento == "checkout.session.async_payment_failed" => PaymentChargeStatus.Failed,
            "unpaid" => PaymentChargeStatus.Pending,
            // PaymentIntent.
            _ => objeto["status"]?.GetValue<string>() switch
            {
                "succeeded" => PaymentChargeStatus.Paid,
                "canceled" => PaymentChargeStatus.Cancelled,
                "requires_payment_method" when tipoDoEvento == "payment_intent.payment_failed" => PaymentChargeStatus.Failed,
                _ => PaymentChargeStatus.Pending,
            },
        };

        DateTime? pagoEm = null;
        if (status == PaymentChargeStatus.Paid)
            pagoEm = objeto["created"] is { } criado && long.TryParse(criado.ToString(), out var unix)
                ? DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime
                : DateTime.UtcNow;

        // `amount_received` é da intent; `amount_total` é da sessão. Os dois em centavos.
        decimal? valor = null;
        if (Centavos(objeto["amount_received"]) is { } recebido && recebido > 0) valor = recebido / 100m;
        else if (status == PaymentChargeStatus.Paid && Centavos(objeto["amount_total"]) is { } total && total > 0) valor = total / 100m;

        return new SituacaoDaCobranca(status, cru, pagoEm, valor, null, MetodoDoStripe(objeto), ParcelasDoStripe(objeto));
    }

    /// <summary>
    /// Meio que o cliente usou. Na sessão vem em <c>payment_method_types</c> (uma lista, mas quando
    /// a sessão está paga o Stripe deixa só o usado) e na intent, no mesmo campo.
    /// </summary>
    private static PaymentMethod? MetodoDoStripe(JsonObject objeto)
    {
        var tipos = objeto["payment_method_types"]?.AsArray();
        if (tipos is null || tipos.Count != 1) return null;

        return tipos[0]?.GetValue<string>() switch
        {
            "pix" => PaymentMethod.Pix,
            "card" => PaymentMethod.Credit,
            "boleto" => PaymentMethod.Boleto,
            _ => null,
        };
    }

    private static int? ParcelasDoStripe(JsonObject objeto) =>
        objeto["payment_method_options"]?["card"]?["installments"]?["plan"]?["count"]?.GetValue<int?>();

    private static long? Centavos(JsonNode? no) =>
        no is not null && long.TryParse(no.ToString(), out var v) ? v : null;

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
            ? "A chave secreta do Stripe foi recusada. Confira em Integrações › Pagamentos online."
            : $"O Stripe recusou a cobrança (HTTP {(int)status}).";
    }

    private static string Cortar(string valor, int max) => valor.Length <= max ? valor : valor[..max];
}
