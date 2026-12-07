using System.Globalization;
using System.Net.Http.Json;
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
/// Cobrança pelo Asaas (INTEGRACOES §7.2): <b>PIX, cartão de crédito (com parcelas) e boleto</b>, ou
/// uma página aberta em que o cliente escolhe. A sequência é esta, porque é a ordem que o Asaas impõe:
/// <list type="number">
///   <item><c>POST /customers</c> — o Asaas não cobra de ninguém: precisa de um cliente cadastrado,
///     com CPF/CNPJ. Sem documento no cadastro, a cobrança não sai e a mensagem diz exatamente isso
///     (em vez de um 400 cru do provedor na cara da recepção).</item>
///   <item><c>POST /payments</c> com <c>billingType</c> = <c>PIX</c> | <c>CREDIT_CARD</c> |
///     <c>BOLETO</c> | <c>UNDEFINED</c> — cria a cobrança. A resposta já traz <c>invoiceUrl</c>, a
///     página do Asaas onde o cliente paga.</item>
///   <item>o artefato do meio escolhido: <c>GET /payments/{id}/pixQrCode</c> (copia-e-cola + PNG do
///     QR) ou <c>GET /payments/{id}/identificationField</c> (linha digitável do boleto). Pedir o
///     errado devolve 400, então a chamada é condicional.</item>
/// </list>
///
/// <b>Cartão não passa por aqui.</b> Número e CVV são digitados no <c>invoiceUrl</c>, no domínio do
/// Asaas. A API tem endpoint para receber dado de cartão e ele NÃO é usado: usar colocaria a oficina
/// dentro do escopo de PCI-DSS em troca de nada.
///
/// O webhook do Asaas é autenticado por um token FIXO que a oficina define no painel dele e repete
/// no nosso card; ele chega no header <c>asaas-access-token</c>. Não é assinatura do corpo, então a
/// comparação é em tempo fixo e o token é obrigatório: sem ele configurado, nenhum webhook é aceito —
/// a URL é pública e aceitar webhook sem conferir nada seria dar baixa em pagamento que não existiu.
/// </summary>
public sealed class AsaasChargeProvider : IPaymentChargeProvider
{
    public const string HttpClientName = "asaas";
    public const string UrlProducao = "https://api.asaas.com/v3";
    public const string UrlSandbox = "https://api-sandbox.asaas.com/v3";
    public const string HeaderDoWebhook = "asaas-access-token";

    /// <summary>Prazo do boleto. Três dias: menos que isso e o cliente recebe um boleto quase vencido.</summary>
    public const int DiasDeBoleto = 3;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IHttpClientFactory _http;
    private readonly IIntegrationSettingsReader _integracoes;
    private readonly ILogger<AsaasChargeProvider> _log;

    public AsaasChargeProvider(IHttpClientFactory http, IIntegrationSettingsReader integracoes,
        ILogger<AsaasChargeProvider> log)
    {
        _http = http;
        _integracoes = integracoes;
        _log = log;
    }

    public PaymentProvider Provider => PaymentProvider.Asaas;

    public bool IsConfigured(Guid tenantId) => _integracoes.IsConfigured(tenantId, IntegrationProviders.Pix);

    /// <summary>O Asaas cobra PIX, cartão e boleto, e tem página própria para o cliente escolher.</summary>
    public bool Suporta(PaymentMethod? metodo) => MeiosDeCobranca.EhCobravel(metodo);

    public async Task<ResultadoDaCobranca> CriarAsync(Guid tenantId, PedidoDeCobranca pedido, CancellationToken ct)
    {
        var (cfg, sec) = await LerAsync(tenantId, ct);
        if (cfg is null || string.IsNullOrWhiteSpace(sec?.AsaasApiKey))
            return ResultadoDaCobranca.Falha("O Asaas não está configurado nesta oficina.");

        var documento = SoDigitos(pedido.DocumentoDoCliente);
        if (documento.Length is not (11 or 14))
            return ResultadoDaCobranca.Falha(
                "O Asaas exige CPF ou CNPJ do cliente para emitir a cobrança. Preencha no cadastro do cliente e tente de novo.");

        try
        {
            var cliente = Cliente(cfg, sec);

            var (clienteId, erroDoCliente) = await ClienteAsync(cliente, pedido, documento, ct);
            if (clienteId is null) return ResultadoDaCobranca.Falha(erroDoCliente!);

            // dueDate é obrigatório e só tem dia. PIX e cartão são para pagar agora, então vale hoje;
            // BOLETO precisa de prazo de verdade, senão nasce vencido — compensação leva dias.
            var ehBoleto = pedido.Metodo == PaymentMethod.Boleto;
            var vencimento = (ehBoleto
                    ? DateTime.UtcNow.AddDays(DiasDeBoleto)
                    : pedido.ExpiraEm ?? DateTime.UtcNow)
                .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            var corpo = new JsonObject
            {
                ["customer"] = clienteId,
                ["billingType"] = BillingType(pedido.Metodo),
                ["value"] = JsonValue.Create(decimal.Round(pedido.Valor, 2)),
                ["dueDate"] = vencimento,
                ["description"] = Cortar(pedido.Descricao, 500),
                ["externalReference"] = Cortar(pedido.Referencia, 60),
            };

            // Parcelamento: o Asaas quer a QUANTIDADE e o VALOR DA PARCELA, não o total parcelado.
            // Mandar `value` + `installmentCount` sem `installmentValue` cobra o total em cada
            // parcela — é o erro clássico desta API.
            if (pedido.Metodo == PaymentMethod.Credit && pedido.Parcelas > 1)
            {
                corpo["installmentCount"] = pedido.Parcelas;
                corpo["installmentValue"] = JsonValue.Create(
                    decimal.Round(pedido.Valor / pedido.Parcelas, 2, MidpointRounding.AwayFromZero));
                corpo.Remove("value");
            }

            using var resposta = await cliente.PostAsJsonAsync("payments", corpo, Json, ct);
            var texto = await resposta.Content.ReadAsStringAsync(ct);
            if (!resposta.IsSuccessStatusCode)
            {
                _log.LogWarning("Asaas recusou a cobrança ({Status}): {Corpo}", (int)resposta.StatusCode, Cortar(texto, 400));
                return ResultadoDaCobranca.Falha(ErroLegivel(texto, resposta.StatusCode));
            }

            var pagamento = JsonNode.Parse(texto)?.AsObject();
            var id = pagamento?["id"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(id))
                return ResultadoDaCobranca.Falha("O Asaas respondeu sem o id da cobrança.");

            // O artefato depende do meio, e é por isso que a chamada extra é condicional: pedir o QR
            // de PIX de um boleto devolve 400, e pedir a linha digitável de um PIX também.
            var qr = pedido.Metodo is null or PaymentMethod.Pix
                ? await QrAsync(cliente, id, ct)
                : default;

            var linha = pedido.Metodo == PaymentMethod.Boleto
                ? await LinhaDigitavelAsync(cliente, id, ct)
                : null;

            return new ResultadoDaCobranca(
                ProviderChargeId: id,
                CopiaECola: qr.CopiaECola ?? linha,
                QrImageBase64: qr.Imagem,
                // `invoiceUrl` é a página do Asaas onde o cliente paga por qualquer meio — e o único
                // lugar onde número de cartão é digitado. `bankSlipUrl` é o PDF do boleto.
                CheckoutUrl: pagamento?["invoiceUrl"]?.GetValue<string>(),
                TxId: pagamento?["externalReference"]?.GetValue<string>() ?? pedido.Referencia,
                ExpiraEm: qr.Expira ?? (ehBoleto ? null : pedido.ExpiraEm),
                ValorLiquido: Decimal(pagamento?["netValue"]),
                StatusCru: pagamento?["status"]?.GetValue<string>());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogWarning(ex, "Asaas indisponível ao criar cobrança do tenant {TenantId}.", tenantId);
            return ResultadoDaCobranca.Falha("O Asaas não respondeu agora. Receba de outra forma ou tente novamente.");
        }
    }

    public async Task<SituacaoDaCobranca?> ConsultarAsync(Guid tenantId, string providerChargeId, CancellationToken ct)
    {
        var (cfg, sec) = await LerAsync(tenantId, ct);
        if (cfg is null || string.IsNullOrWhiteSpace(sec?.AsaasApiKey)) return null;

        try
        {
            using var resposta = await Cliente(cfg, sec).GetAsync($"payments/{Uri.EscapeDataString(providerChargeId)}", ct);
            if (!resposta.IsSuccessStatusCode) return null;

            var no = JsonNode.Parse(await resposta.Content.ReadAsStringAsync(ct))?.AsObject();
            return no is null ? null : Traduzir(no);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogWarning(ex, "Asaas indisponível ao consultar a cobrança {Cobranca}.", providerChargeId);
            return null;
        }
    }

    public async Task<EventoDeCobranca?> LerWebhook(Guid tenantId, string corpo,
        IReadOnlyDictionary<string, string> headers, CancellationToken ct)
    {
        var (_, sec) = await LerAsync(tenantId, ct);
        var esperado = sec?.AsaasWebhookToken?.Trim();
        if (string.IsNullOrWhiteSpace(esperado))
        {
            _log.LogWarning("Webhook do Asaas recusado: o tenant {TenantId} não configurou o token.", tenantId);
            return null;
        }

        headers.TryGetValue(HeaderDoWebhook, out var recebido);
        if (!IguaisEmTempoFixo(recebido, esperado))
        {
            _log.LogWarning("Webhook do Asaas recusado: token não confere (tenant {TenantId}).", tenantId);
            return null;
        }

        try
        {
            var raiz = JsonNode.Parse(corpo)?.AsObject();
            var pagamento = raiz?["payment"]?.AsObject();
            var id = pagamento?["id"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(id)) return null;

            return new EventoDeCobranca(id, Traduzir(pagamento!));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogWarning(ex, "Webhook do Asaas com corpo ilegível.");
            return null;
        }
    }

    // ───────────────────────── Interno ─────────────────────────

    private async Task<(PixConfig? Config, PixSecrets? Segredos)> LerAsync(Guid tenantId, CancellationToken ct)
    {
        var snap = await _integracoes.GetAsync<PixConfig, PixSecrets>(tenantId, IntegrationProviders.Pix, ct);
        if (snap is null || !snap.Enabled) return (null, null);
        if (!"asaas".Equals(snap.Config.Provedor?.Trim(), StringComparison.OrdinalIgnoreCase)) return (null, null);
        return (snap.Config, snap.Secrets);
    }

    private HttpClient Cliente(PixConfig cfg, PixSecrets sec)
    {
        var http = _http.CreateClient(HttpClientName);
        // A BARRA NO FIM É OBRIGATÓRIA e as rotas abaixo NÃO podem começar com "/": com `BaseAddress`
        // terminando sem barra (ou rota com barra inicial), o .NET resolve a URI relativa a partir da
        // RAIZ e descarta o `/v3` — o Asaas respondia 404 em tudo. Pego no primeiro teste contra o
        // sandbox de verdade; nenhum teste com dublê acharia isto.
        http.BaseAddress = new Uri((cfg.Sandbox ? UrlSandbox : UrlProducao) + "/");
        http.DefaultRequestHeaders.Remove("access_token");
        http.DefaultRequestHeaders.Add("access_token", sec.AsaasApiKey!.Trim());
        return http;
    }

    /// <summary>
    /// Acha ou cria o cliente no Asaas. A busca por CPF/CNPJ vem primeiro porque cadastrar duas vezes
    /// o mesmo cliente enche o painel da oficina de duplicatas (o Asaas aceita e não reclama).
    /// </summary>
    private async Task<(string? Id, string? Erro)> ClienteAsync(HttpClient http, PedidoDeCobranca pedido, string documento,
        CancellationToken ct)
    {
        using var busca = await http.GetAsync($"customers?cpfCnpj={documento}&limit=1", ct);
        if (busca.IsSuccessStatusCode)
        {
            var lista = JsonNode.Parse(await busca.Content.ReadAsStringAsync(ct))?["data"]?.AsArray();
            var existente = lista is { Count: > 0 } ? lista[0]?["id"]?.GetValue<string>() : null;
            if (!string.IsNullOrWhiteSpace(existente)) return (existente, null);
        }
        // 401 já na BUSCA é chave recusada, e não cliente inexistente: dizer "confira o CPF" aqui
        // manda a recepção procurar defeito no cadastro do cliente enquanto o problema é a chave.
        else if (busca.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            return (null, "A chave de API do Asaas foi recusada. Confira em Integrações › Pagamentos online.");
        }

        var corpo = new JsonObject
        {
            ["name"] = Cortar(string.IsNullOrWhiteSpace(pedido.NomeDoCliente) ? "Cliente" : pedido.NomeDoCliente!, 100),
            ["cpfCnpj"] = documento,
        };
        if (!string.IsNullOrWhiteSpace(pedido.EmailDoCliente)) corpo["email"] = pedido.EmailDoCliente!.Trim();

        using var criacao = await http.PostAsJsonAsync("customers", corpo, Json, ct);
        var resposta = await criacao.Content.ReadAsStringAsync(ct);

        if (!criacao.IsSuccessStatusCode)
        {
            _log.LogWarning("Asaas recusou o cliente: {Corpo}", Cortar(resposta, 400));
            return (null, ErroLegivel(resposta, criacao.StatusCode));
        }

        var id = JsonNode.Parse(resposta)?["id"]?.GetValue<string>();
        return string.IsNullOrWhiteSpace(id)
            ? (null, "O Asaas respondeu sem o id do cliente.")
            : (id, null);
    }

    private async Task<(string? CopiaECola, string? Imagem, DateTime? Expira)> QrAsync(HttpClient http, string id, CancellationToken ct)
    {
        try
        {
            using var resposta = await http.GetAsync($"payments/{Uri.EscapeDataString(id)}/pixQrCode", ct);
            if (!resposta.IsSuccessStatusCode) return (null, null, null);

            var no = JsonNode.Parse(await resposta.Content.ReadAsStringAsync(ct))?.AsObject();
            var expira = no?["expirationDate"]?.GetValue<string>();

            return (
                no?["payload"]?.GetValue<string>(),
                no?["encodedImage"]?.GetValue<string>(),
                DateTime.TryParse(expira, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var d)
                    ? d
                    : null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Cobrança criada e QR não veio: a cobrança EXISTE, então não se desfaz nada. A tela
            // mostra "cobrança criada, buscando o QR" e a consulta seguinte traz o código.
            _log.LogWarning(ex, "Asaas criou a cobrança {Id} mas não devolveu o QR.", id);
            return (null, null, null);
        }
    }

    /// <summary>
    /// Linha digitável do boleto (<c>GET /payments/{id}/identificationField</c>). É o que a pessoa
    /// cola no aplicativo do banco; sem ela sobra o PDF, que no celular dá muito mais trabalho.
    /// </summary>
    private async Task<string?> LinhaDigitavelAsync(HttpClient http, string id, CancellationToken ct)
    {
        try
        {
            using var resposta = await http.GetAsync($"payments/{Uri.EscapeDataString(id)}/identificationField", ct);
            if (!resposta.IsSuccessStatusCode) return null;

            var no = JsonNode.Parse(await resposta.Content.ReadAsStringAsync(ct))?.AsObject();
            return no?["identificationField"]?.GetValue<string>() ?? no?["barCode"]?.GetValue<string>();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Boleto criado e linha não veio: a cobrança EXISTE. O link do Asaas (`invoiceUrl`)
            // mostra o boleto, e a consulta seguinte traz a linha.
            _log.LogWarning(ex, "Asaas criou o boleto {Id} mas não devolveu a linha digitável.", id);
            return null;
        }
    }

    /// <summary>
    /// Status do Asaas → o nosso. <c>RECEIVED</c> é "caiu na conta" e <c>CONFIRMED</c> é "confirmado
    /// pelo banco"; para PIX os dois valem como pago. <c>RECEIVED_IN_CASH</c> é baixa manual feita no
    /// painel do Asaas e também conta — o dinheiro entrou.
    ///
    /// <b>No cartão, <c>CONFIRMED</c> não é dinheiro na conta</b>: é compra aprovada, e o repasse do
    /// Asaas vem em 30 dias (ou antecipado). Conta como pago porque, para a OS, o cliente pagou — a
    /// data do repasse é assunto do extrato do Asaas, não do saldo da ordem de serviço.
    /// </summary>
    private static SituacaoDaCobranca Traduzir(JsonObject pagamento)
    {
        var cru = pagamento["status"]?.GetValue<string>();
        var status = (cru ?? string.Empty).ToUpperInvariant() switch
        {
            "RECEIVED" or "CONFIRMED" or "RECEIVED_IN_CASH" => PaymentChargeStatus.Paid,
            "REFUNDED" or "REFUND_REQUESTED" or "CHARGEBACK_REQUESTED" or "CHARGEBACK_DISPUTE" => PaymentChargeStatus.Failed,
            "OVERDUE" => PaymentChargeStatus.Expired,
            "DELETED" => PaymentChargeStatus.Cancelled,
            _ => PaymentChargeStatus.Pending,
        };

        DateTime? pagoEm = null;
        var data = pagamento["paymentDate"]?.GetValue<string>() ?? pagamento["clientPaymentDate"]?.GetValue<string>();
        if (DateTime.TryParse(data, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var d))
            pagoEm = d;

        // No parcelado, `value` é o valor DA PARCELA e `installment` aponta o grupo. O que a OS
        // recebeu é o total: usa-se `netValue` ou o valor × parcelas quando houver parcelamento.
        var parcelas = pagamento["installmentCount"]?.GetValue<int?>();
        var valor = Decimal(pagamento["value"]);
        if (parcelas is > 1 && valor is { } porParcela) valor = decimal.Round(porParcela * parcelas.Value, 2);

        return new SituacaoDaCobranca(
            status,
            cru,
            status == PaymentChargeStatus.Paid ? pagoEm ?? DateTime.UtcNow : pagoEm,
            valor,
            Decimal(pagamento["netValue"]),
            MetodoDoBillingType(pagamento["billingType"]?.GetValue<string>()),
            parcelas);
    }

    /// <summary>Nosso meio → <c>billingType</c> do Asaas. <c>null</c> = o cliente escolhe na página dele.</summary>
    private static string BillingType(PaymentMethod? metodo) => metodo switch
    {
        PaymentMethod.Pix => "PIX",
        PaymentMethod.Credit => "CREDIT_CARD",
        PaymentMethod.Boleto => "BOLETO",
        _ => "UNDEFINED",
    };

    /// <summary>
    /// <c>billingType</c> do Asaas → nosso meio. É por aqui que se descobre que o cliente, num link
    /// aberto, escolheu cartão e não PIX — e a taxa no resumo do dia depende disso.
    /// </summary>
    private static PaymentMethod? MetodoDoBillingType(string? billingType) => billingType?.ToUpperInvariant() switch
    {
        "PIX" => PaymentMethod.Pix,
        "CREDIT_CARD" => PaymentMethod.Credit,
        "DEBIT_CARD" => PaymentMethod.Debit,
        "BOLETO" => PaymentMethod.Boleto,
        "TRANSFER" => PaymentMethod.Transfer,
        _ => null,
    };

    private static decimal? Decimal(JsonNode? no) =>
        no is not null && decimal.TryParse(no.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var d) ? d : null;

    /// <summary>A mensagem do Asaas, quando ele manda uma legível, em vez do código HTTP.</summary>
    private static string ErroLegivel(string corpo, System.Net.HttpStatusCode status)
    {
        try
        {
            var erro = JsonNode.Parse(corpo)?["errors"]?.AsArray();
            var descricao = erro is { Count: > 0 } ? erro[0]?["description"]?.GetValue<string>() : null;
            if (!string.IsNullOrWhiteSpace(descricao)) return $"O Asaas recusou: {descricao}";
        }
        catch (JsonException)
        {
            // Corpo não-JSON: cai na mensagem genérica.
        }

        return status == System.Net.HttpStatusCode.Unauthorized
            ? "A chave de API do Asaas foi recusada. Confira em Integrações › Pagamentos online."
            : $"O Asaas recusou a cobrança (HTTP {(int)status}).";
    }

    private static string SoDigitos(string? valor) =>
        string.IsNullOrWhiteSpace(valor) ? string.Empty : new string(valor.Where(char.IsAsciiDigit).ToArray());

    private static string Cortar(string valor, int max) =>
        valor.Length <= max ? valor : valor[..max];

    private static bool IguaisEmTempoFixo(string? a, string? b) =>
        !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b)
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a.Trim()), Encoding.UTF8.GetBytes(b));
}
