using System.Net;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Integrations;
using MareAuto.Infrastructure.Services.Payments;
using MareAuto.Tests.Veiculos;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Financeiro;

/// <summary>
/// O cliente HTTP do Asaas (INTEGRACOES §7.2): URL montada, sequência de chamadas e tradução de status.
///
/// <b>Este arquivo nasceu de um defeito que só o teste contra o sandbox de verdade achou.</b> Com
/// <c>BaseAddress = "https://api-sandbox.asaas.com/v3"</c> (sem barra no fim) e rota <c>"/customers"</c>
/// (com barra no começo), o .NET resolve a URI relativa a partir da RAIZ e descarta o <c>/v3</c>: o
/// Asaas respondia <b>404 em tudo</b>. Nenhum teste de orquestração com dublê pegaria isso, porque o
/// dublê é chamado depois da montagem da URL. Por isso o primeiro teste aqui olha a URL.
/// </summary>
public class AsaasPixChargeProviderTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();

    private sealed class IntegracoesFake(bool sandbox = true) : IIntegrationSettingsReader
    {
        public Task<IntegrationSnapshot<TConfig, TSecrets>?> GetAsync<TConfig, TSecrets>(
            Guid tenantId, string provider, CancellationToken ct)
            where TConfig : class, new()
            where TSecrets : class, new()
        {
            var config = new TConfig();
            if (config is PixConfig pix)
            {
                pix.Provedor = "asaas";
                pix.Sandbox = sandbox;
            }

            var segredos = new TSecrets();
            if (segredos is PixSecrets s)
            {
                s.AsaasApiKey = "$aact_chave";
                s.AsaasWebhookToken = "token-do-webhook";
            }

            return Task.FromResult<IntegrationSnapshot<TConfig, TSecrets>?>(
                new IntegrationSnapshot<TConfig, TSecrets>(true, config, segredos, IntegrationStatus.Ok, null, null));
        }

        public bool IsConfigured(Guid tenantId, string provider) => true;

        public void Invalidate(Guid tenantId, string provider) { }
    }

    /// <summary>Responde cada rota do Asaas com o JSON que ele devolve de verdade.</summary>
    private static (AsaasPixChargeProvider Provedor, HandlerFalso Handler) Montar(bool sandbox = true)
    {
        var handler = new HandlerFalso(req =>
        {
            var url = req.RequestUri!.ToString();

            string corpo = url switch
            {
                _ when url.Contains("/customers?") => """{"data":[{"id":"cus_1"}]}""",
                _ when url.EndsWith("/pixQrCode", StringComparison.Ordinal) =>
                    """{"payload":"00020126…","encodedImage":"iVBORw0K","expirationDate":"2026-12-08 10:00:00"}""",
                _ when url.EndsWith("/payments", StringComparison.Ordinal) =>
                    """{"id":"pay_1","status":"PENDING","externalReference":"OS93"}""",
                _ => """{"id":"pay_1","status":"RECEIVED","value":389.9,"paymentDate":"2026-12-07"}""",
            };

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(corpo, System.Text.Encoding.UTF8, "application/json"),
            };
        });

        var provedor = new AsaasPixChargeProvider(
            new FabricaFalsa(handler), new IntegracoesFake(sandbox), NullLogger<AsaasPixChargeProvider>.Instance);

        return (provedor, handler);
    }

    private static PedidoDeCobranca Pedido() =>
        new(389.9m, "OS93", "OS 93 — serviços automotivos", DateTime.UtcNow.AddHours(1), "Sidney Mota", "39053344705", null);

    [Fact]
    public async Task Toda_chamada_mantem_o_v3_no_caminho()
    {
        var (provedor, handler) = Montar();

        await provedor.CriarAsync(Tenant, Pedido(), default);

        Assert.NotEmpty(handler.Chamadas);
        foreach (var url in handler.Chamadas)
            Assert.StartsWith("https://api-sandbox.asaas.com/v3/", url, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Producao_usa_o_host_de_producao()
    {
        var (provedor, handler) = Montar(sandbox: false);

        await provedor.CriarAsync(Tenant, Pedido(), default);

        Assert.All(handler.Chamadas, url => Assert.StartsWith("https://api.asaas.com/v3/", url, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Cria_na_ordem_que_o_asaas_impoe_e_devolve_o_qr()
    {
        var (provedor, handler) = Montar();

        var resultado = await provedor.CriarAsync(Tenant, Pedido(), default);

        Assert.True(resultado.Ok);
        Assert.Equal("pay_1", resultado.ProviderChargeId);
        Assert.Equal("00020126…", resultado.CopiaECola);
        Assert.Equal("iVBORw0K", resultado.QrImageBase64);
        Assert.Equal("OS93", resultado.TxId);

        // cliente → cobrança → QR. O QR só existe depois da cobrança, e a cobrança só com cliente.
        Assert.Contains("/customers", handler.Chamadas[0]);
        Assert.EndsWith("/payments", handler.Chamadas[1], StringComparison.Ordinal);
        Assert.EndsWith("/pixQrCode", handler.Chamadas[2], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_chave_vai_no_header_access_token()
    {
        var (provedor, handler) = Montar();

        await provedor.CriarAsync(Tenant, Pedido(), default);

        Assert.True(handler.Pedidos[0].Headers.TryGetValues("access_token", out var valores));
        Assert.Equal("$aact_chave", Assert.Single(valores));
    }

    [Fact]
    public async Task Cliente_sem_cpf_nao_chega_a_chamar_o_asaas()
    {
        var (provedor, handler) = Montar();

        var resultado = await provedor.CriarAsync(
            Tenant, Pedido() with { DocumentoDoCliente = null }, default);

        Assert.False(resultado.Ok);
        Assert.Contains("CPF", resultado.Erro);
        // Nem uma chamada: o Asaas rejeitaria, e a mensagem daqui é a que a recepção entende.
        Assert.Empty(handler.Chamadas);
    }

    [Fact]
    public async Task Webhook_sem_o_token_certo_e_recusado()
    {
        var (provedor, _) = Montar();
        var corpo = """{"event":"PAYMENT_RECEIVED","payment":{"id":"pay_1","status":"RECEIVED","value":389.9}}""";

        var semHeader = await provedor.LerWebhook(Tenant, corpo, Vazio, default);
        var errado = await provedor.LerWebhook(Tenant, corpo, Com("asaas-access-token", "outro"), default);
        var certo = await provedor.LerWebhook(Tenant, corpo, Com("asaas-access-token", "token-do-webhook"), default);

        Assert.Null(semHeader);
        Assert.Null(errado);
        Assert.NotNull(certo);
        Assert.Equal("pay_1", certo!.ProviderChargeId);
        Assert.Equal(PaymentChargeStatus.Paid, certo.Situacao.Status);
        Assert.Equal(389.9m, certo.Situacao.ValorPago);
    }

    [Theory]
    [InlineData("RECEIVED", PaymentChargeStatus.Paid)]
    [InlineData("CONFIRMED", PaymentChargeStatus.Paid)]
    [InlineData("RECEIVED_IN_CASH", PaymentChargeStatus.Paid)]
    [InlineData("PENDING", PaymentChargeStatus.Pending)]
    [InlineData("OVERDUE", PaymentChargeStatus.Expired)]
    [InlineData("REFUNDED", PaymentChargeStatus.Failed)]
    [InlineData("CHARGEBACK_REQUESTED", PaymentChargeStatus.Failed)]
    [InlineData("DELETED", PaymentChargeStatus.Cancelled)]
    [InlineData("INVENTADO", PaymentChargeStatus.Pending)]
    public async Task Status_do_asaas_vira_o_nosso(string cru, PaymentChargeStatus esperado)
    {
        var (provedor, _) = Montar();
        var corpo = "{\"payment\":{\"id\":\"pay_1\",\"status\":\"" + cru + "\"}}";

        var evento = await provedor.LerWebhook(Tenant, corpo, Com("asaas-access-token", "token-do-webhook"), default);

        Assert.Equal(esperado, evento!.Situacao.Status);
    }

    private static readonly IReadOnlyDictionary<string, string> Vazio =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    private static IReadOnlyDictionary<string, string> Com(string chave, string valor) =>
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [chave] = valor };
}
