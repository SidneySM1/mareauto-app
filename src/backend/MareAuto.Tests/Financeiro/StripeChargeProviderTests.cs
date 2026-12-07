using System.Net;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Integrations;
using MareAuto.Infrastructure.Services.Payments;
using MareAuto.Tests.Veiculos;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Financeiro;

/// <summary>
/// O cliente HTTP do Stripe (INTEGRACOES §7.3). O que está travado aqui é a decisão que mais pesa na
/// tela: <b>PIX vai por PaymentIntent</b> (o BR Code volta na hora e a recepção mostra o QR no
/// balcão) e <b>cartão/boleto/escolha do cliente vão por Checkout Session</b> (página hospedada, que
/// é o único lugar onde número de cartão é digitado).
///
/// Dois erros que este arquivo impede de voltar: mandar reais em vez de CENTAVOS (R$ 189,90 viraria
/// R$ 1,89) e mandar JSON numa API que é de formulário (400 em tudo).
/// </summary>
public class StripeChargeProviderTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();

    private sealed class IntegracoesFake(string[]? metodos = null, bool clienteEscolhe = true) : IIntegrationSettingsReader
    {
        public Task<IntegrationSnapshot<TConfig, TSecrets>?> GetAsync<TConfig, TSecrets>(
            Guid tenantId, string provider, CancellationToken ct)
            where TConfig : class, new()
            where TSecrets : class, new()
        {
            var config = new TConfig();
            if (config is PixConfig pix)
            {
                pix.Provedor = "stripe";
                pix.Metodos = metodos ?? ["Pix", "Credit", "Boleto"];
                pix.PermitirClienteEscolher = clienteEscolhe;
            }

            var segredos = new TSecrets();
            if (segredos is PixSecrets s)
            {
                s.StripeSecretKey = "sk_test_123";
                s.StripeWebhookSecret = "whsec_123";
            }

            return Task.FromResult<IntegrationSnapshot<TConfig, TSecrets>?>(
                new IntegrationSnapshot<TConfig, TSecrets>(true, config, segredos, IntegrationStatus.Ok, null, null));
        }

        public bool IsConfigured(Guid tenantId, string provider) => true;

        public void Invalidate(Guid tenantId, string provider) { }
    }

    private static (StripeChargeProvider Provedor, HandlerFalso Handler) Montar(
        string[]? metodos = null, bool clienteEscolhe = true)
    {
        var handler = new HandlerFalso(req =>
        {
            var url = req.RequestUri!.ToString();

            string corpo = url.Contains("/checkout/sessions")
                ? """
                  {"id":"cs_1","url":"https://checkout.stripe.com/c/pay/cs_1","payment_status":"unpaid",
                   "status":"open","expires_at":1796000000,"amount_total":38990}
                  """
                : """
                  {"id":"pi_1","status":"requires_action","next_action":{"pix_display_qr_code":
                   {"data":"00020126…","expires_at":1796000000,"hosted_instructions_url":"https://stripe.com/pix/pi_1"}}}
                  """;

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(corpo, System.Text.Encoding.UTF8, "application/json"),
            };
        });

        var provedor = new StripeChargeProvider(
            new FabricaFalsa(handler), new IntegracoesFake(metodos, clienteEscolhe), NullLogger<StripeChargeProvider>.Instance);

        return (provedor, handler);
    }

    private static PedidoDeCobranca Pedido() =>
        new(389.9m, "OS93", "OS 93 — serviços automotivos", PaymentMethod.Pix, 1,
            DateTime.UtcNow.AddHours(1), "Sidney Mota", "39053344705", "sidney@exemplo.com",
            "https://oficina.exemplo/p/os/tok");

    private static string Corpo(HandlerFalso handler) => handler.Corpos[0];

    // ───────────────────────── PIX: intent, com QR na hora ─────────────────────────

    [Fact]
    public async Task Pix_usa_payment_intent_e_devolve_o_br_code_na_hora()
    {
        var (provedor, handler) = Montar();

        var resultado = await provedor.CriarAsync(Tenant, Pedido(), default);

        Assert.True(resultado.Ok);
        Assert.Equal("pi_1", resultado.ProviderChargeId);
        Assert.Equal("00020126…", resultado.CopiaECola);
        Assert.Contains("/payment_intents", handler.Chamadas[0]);
        // Nada de página hospedada para ler um QR que já temos.
        Assert.DoesNotContain("/checkout/sessions", handler.Chamadas[0]);
    }

    [Fact]
    public async Task O_valor_vai_em_centavos()
    {
        var (provedor, handler) = Montar();

        await provedor.CriarAsync(Tenant, Pedido(), default);

        // R$ 389,90 → 38990. Mandar "389.9" cobraria R$ 3,89.
        Assert.Contains("amount=38990", Corpo(handler));
    }

    [Fact]
    public async Task O_corpo_e_formulario_e_nao_json()
    {
        var (provedor, handler) = Montar();

        await provedor.CriarAsync(Tenant, Pedido(), default);

        Assert.Equal("application/x-www-form-urlencoded", handler.Pedidos[0].Content!.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task A_chave_vai_como_bearer_e_com_idempotencia()
    {
        var (provedor, handler) = Montar();

        await provedor.CriarAsync(Tenant, Pedido(), default);

        Assert.Equal("Bearer", handler.Pedidos[0].Headers.Authorization!.Scheme);
        Assert.Equal("sk_test_123", handler.Pedidos[0].Headers.Authorization!.Parameter);
        // Dois cliques no botão criam UMA cobrança.
        Assert.True(handler.Pedidos[0].Headers.Contains("Idempotency-Key"));
    }

    // ───────────────────────── cartão e boleto: página hospedada ─────────────────────────

    [Fact]
    public async Task Cartao_usa_checkout_session_e_devolve_o_link()
    {
        var (provedor, handler) = Montar();

        var resultado = await provedor.CriarAsync(Tenant, Pedido() with { Metodo = PaymentMethod.Credit }, default);

        Assert.True(resultado.Ok);
        Assert.Equal("cs_1", resultado.ProviderChargeId);
        Assert.Equal("https://checkout.stripe.com/c/pay/cs_1", resultado.CheckoutUrl);
        Assert.Contains("/checkout/sessions", handler.Chamadas[0]);

        var corpo = Corpo(handler);
        Assert.Contains("payment_method_types%5B%5D=card", corpo);
        Assert.Contains("mode=payment", corpo);
        // O retorno é o acompanhamento público da OS; sem success_url o Stripe recusa a sessão.
        Assert.Contains("success_url=https%3A%2F%2Foficina.exemplo%2Fp%2Fos%2Ftok", corpo);
    }

    [Fact]
    public async Task Cartao_parcelado_habilita_parcelas_na_sessao()
    {
        var (provedor, handler) = Montar();

        await provedor.CriarAsync(Tenant, Pedido() with { Metodo = PaymentMethod.Credit, Parcelas = 6 }, default);

        Assert.Contains("payment_method_options%5Bcard%5D%5Binstallments%5D%5Benabled%5D=true", Corpo(handler));
    }

    [Fact]
    public async Task Boleto_usa_checkout_session_com_prazo_em_dias()
    {
        var (provedor, handler) = Montar();

        await provedor.CriarAsync(Tenant, Pedido() with { Metodo = PaymentMethod.Boleto }, default);

        var corpo = Corpo(handler);
        Assert.Contains("payment_method_types%5B%5D=boleto", corpo);
        Assert.Contains($"expires_after_days%5D={StripeChargeProvider.DiasDeBoleto}", corpo);
    }

    [Fact]
    public async Task Cliente_escolhe_abre_os_meios_que_a_oficina_habilitou()
    {
        var (provedor, handler) = Montar(metodos: ["Credit", "Boleto"]);

        await provedor.CriarAsync(Tenant, Pedido() with { Metodo = null }, default);

        var corpo = Corpo(handler);
        Assert.Contains("payment_method_types%5B%5D=card", corpo);
        Assert.Contains("payment_method_types%5B%5D=boleto", corpo);
        // PIX desligado pela oficina não aparece na página, mesmo com o cliente escolhendo.
        Assert.DoesNotContain("payment_method_types%5B%5D=pix", corpo);
    }

    [Fact]
    public async Task Sem_nenhum_meio_habilitado_nao_cria_sessao()
    {
        var (provedor, handler) = Montar(metodos: []);

        var resultado = await provedor.CriarAsync(Tenant, Pedido() with { Metodo = null }, default);

        Assert.False(resultado.Ok);
        Assert.Contains("Nenhum meio", resultado.Erro);
        Assert.Empty(handler.Chamadas);
    }

    // ───────────────────────── consulta e webhook ─────────────────────────

    [Fact]
    public async Task A_consulta_escolhe_a_rota_pelo_prefixo_do_id()
    {
        var (provedor, handler) = Montar();

        await provedor.ConsultarAsync(Tenant, "cs_1", default);
        await provedor.ConsultarAsync(Tenant, "pi_1", default);

        Assert.Contains("/checkout/sessions/cs_1", handler.Chamadas[0]);
        Assert.Contains("/payment_intents/pi_1", handler.Chamadas[1]);
    }

    [Fact]
    public async Task Sessao_paga_vira_pago_com_o_meio_e_o_valor()
    {
        var (provedor, _) = Montar();
        var corpo = """
            {"type":"checkout.session.completed","data":{"object":{"id":"cs_1","payment_status":"paid",
             "status":"complete","amount_total":38990,"payment_method_types":["card"],"created":1796000000,
             "payment_method_options":{"card":{"installments":{"plan":{"count":3}}}}}}}
            """;

        var evento = await provedor.LerWebhook(Tenant, corpo, Assinado(corpo), default);

        Assert.NotNull(evento);
        Assert.Equal("cs_1", evento!.ProviderChargeId);
        Assert.Equal(PaymentChargeStatus.Paid, evento.Situacao.Status);
        Assert.Equal(PaymentMethod.Credit, evento.Situacao.Metodo);
        Assert.Equal(389.90m, evento.Situacao.ValorPago);
        Assert.Equal(3, evento.Situacao.Parcelas);
    }

    [Fact]
    public async Task Boleto_que_compensa_dias_depois_tambem_da_baixa()
    {
        var (provedor, _) = Montar();
        // `async_payment_succeeded` é o evento do boleto: chega dias depois da sessão.
        var corpo = """
            {"type":"checkout.session.async_payment_succeeded","data":{"object":{"id":"cs_1",
             "payment_status":"paid","status":"complete","amount_total":38990,"payment_method_types":["boleto"]}}}
            """;

        var evento = await provedor.LerWebhook(Tenant, corpo, Assinado(corpo), default);

        Assert.Equal(PaymentChargeStatus.Paid, evento!.Situacao.Status);
        Assert.Equal(PaymentMethod.Boleto, evento.Situacao.Metodo);
    }

    [Fact]
    public async Task Boleto_recusado_vira_falha_e_sessao_expirada_vira_vencida()
    {
        var (provedor, _) = Montar();

        var falhou = """
            {"type":"checkout.session.async_payment_failed","data":{"object":{"id":"cs_1",
             "payment_status":"unpaid","status":"open"}}}
            """;
        var expirou = """
            {"type":"checkout.session.expired","data":{"object":{"id":"cs_1",
             "payment_status":"unpaid","status":"expired"}}}
            """;

        Assert.Equal(PaymentChargeStatus.Failed,
            (await provedor.LerWebhook(Tenant, falhou, Assinado(falhou), default))!.Situacao.Status);
        Assert.Equal(PaymentChargeStatus.Expired,
            (await provedor.LerWebhook(Tenant, expirou, Assinado(expirou), default))!.Situacao.Status);
    }

    [Fact]
    public async Task Evento_que_nao_e_de_pagamento_e_ignorado_em_silencio()
    {
        var (provedor, _) = Montar();
        var corpo = """{"type":"customer.created","data":{"object":{"id":"cus_1"}}}""";

        // Devolver erro faria o Stripe repetir por horas.
        Assert.Null(await provedor.LerWebhook(Tenant, corpo, Assinado(corpo), default));
    }

    private static IReadOnlyDictionary<string, string> Assinado(string corpo)
    {
        var t = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var mac = Convert.ToHexStringLower(System.Security.Cryptography.HMACSHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes("whsec_123"), System.Text.Encoding.UTF8.GetBytes($"{t}.{corpo}")));

        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Stripe-Signature"] = $"t={t},v1={mac}",
        };
    }
}
