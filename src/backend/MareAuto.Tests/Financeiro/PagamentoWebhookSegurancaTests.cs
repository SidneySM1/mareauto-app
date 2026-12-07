using System.Security.Cryptography;
using System.Text;
using MareAuto.Infrastructure.Services.Finance;
using MareAuto.Infrastructure.Services.Messaging;
using MareAuto.Infrastructure.Services.Payments;

namespace MareAuto.Tests.Financeiro;

/// <summary>
/// A porta de entrada do dinheiro (API §18.1). Um POST aceito aqui dá baixa num pagamento, então
/// este arquivo existe para provar que ela não abre com nada menos que a assinatura certa.
///
/// São dois cadeados independentes, e cada teste mede um:
/// <list type="number">
///   <item>a <c>tenantKey</c> da URL, derivada com <c>info="pagamentos"</c> — a do WhatsApp NÃO serve;</item>
///   <item>a assinatura do provedor: HMAC do corpo cru no Stripe, token fixo no Asaas.</item>
/// </list>
/// </summary>
public class PixWebhookSegurancaTests
{
    private const string Segredo = "um-segredo-de-pelo-menos-32-caracteres-aqui";
    private const string Whsec = "whsec_teste_123";

    private static readonly Guid Tenant = Guid.Parse("0193f4a0-0000-7000-8000-000000000001");

    // ───────────────────────── a chave da URL ─────────────────────────

    [Fact]
    public void A_chave_de_pagamentos_nao_e_a_chave_do_whatsapp()
    {
        var pagamentos = new PagamentoWebhookTenantKey(Segredo).Gerar("mare", Tenant, 1);
        var whats = new WebhookTenantKey(Segredo).Gerar("mare", Tenant, 1);

        // Mesma oficina, mesmo segredo, URLs DIFERENTES: a do WhatsApp fica em painel de terceiro e
        // em prints de suporte, e não pode servir para disparar baixa de pagamento.
        Assert.NotEqual(whats, pagamentos);
        Assert.False(new PagamentoWebhookTenantKey(Segredo).Conferir(whats, "mare", Tenant, 1));
    }

    [Fact]
    public void A_chave_de_pagamentos_confere_contra_a_propria_oficina_e_versao()
    {
        var chaves = new PagamentoWebhookTenantKey(Segredo);
        var chave = chaves.Gerar("mare", Tenant, 1);

        Assert.True(chaves.Conferir(chave, "mare", Tenant, 1));

        // Rotacionar PublicTokenVersion invalida a URL antiga — é para isso que a rotação existe.
        Assert.False(chaves.Conferir(chave, "mare", Tenant, 2));
        // Outra oficina com o mesmo slug forjado também não passa.
        Assert.False(chaves.Conferir(chave, "mare", Guid.CreateVersion7(), 1));
        Assert.False(chaves.Conferir(null, "mare", Tenant, 1));
        Assert.False(chaves.Conferir("mare-aaaaaaaaaaaa", "mare", Tenant, 1));
    }

    // ───────────────────────── a assinatura do Stripe ─────────────────────────

    [Fact]
    public void Assinatura_valida_do_stripe_passa()
    {
        var corpo = """{"type":"payment_intent.succeeded","data":{"object":{"id":"pi_1","status":"succeeded"}}}""";
        var agora = DateTime.UtcNow;

        Assert.True(StripeChargeProvider.AssinaturaConfere(corpo, Cabecalho(corpo, agora), Whsec, agora));
    }

    [Fact]
    public void Corpo_alterado_invalida_a_assinatura()
    {
        var original = """{"data":{"object":{"id":"pi_1","amount_received":1000}}}""";
        var adulterado = """{"data":{"object":{"id":"pi_1","amount_received":100000}}}""";
        var agora = DateTime.UtcNow;

        var cabecalho = Cabecalho(original, agora);

        // O ataque óbvio: pegar um webhook legítimo e trocar o valor.
        Assert.False(StripeChargeProvider.AssinaturaConfere(adulterado, cabecalho, Whsec, agora));
    }

    [Fact]
    public void Webhook_antigo_reenviado_e_recusado()
    {
        var corpo = """{"id":"evt_1"}""";
        var velho = DateTime.UtcNow.AddMinutes(-30);

        // Assinatura perfeita, carimbo de meia hora atrás: é replay de um webhook capturado.
        Assert.False(StripeChargeProvider.AssinaturaConfere(corpo, Cabecalho(corpo, velho), Whsec, DateTime.UtcNow));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("qualquer-coisa")]
    [InlineData("t=123")]
    [InlineData("v1=abc")]
    [InlineData("t=abc,v1=def")]
    public void Cabecalho_malformado_e_recusado(string? cabecalho)
    {
        Assert.False(StripeChargeProvider.AssinaturaConfere("""{"id":"evt_1"}""", cabecalho, Whsec, DateTime.UtcNow));
    }

    [Fact]
    public void Segredo_errado_e_recusado()
    {
        var corpo = """{"id":"evt_1"}""";
        var agora = DateTime.UtcNow;

        Assert.False(StripeChargeProvider.AssinaturaConfere(corpo, Cabecalho(corpo, agora), "whsec_outro", agora));
    }

    /// <summary>Monta o header como o Stripe monta: <c>t={unix},v1={hmac("t.corpo")}</c>.</summary>
    private static string Cabecalho(string corpo, DateTime quando)
    {
        var t = new DateTimeOffset(quando, TimeSpan.Zero).ToUnixTimeSeconds();
        var mac = Convert.ToHexStringLower(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(Whsec), Encoding.UTF8.GetBytes($"{t}.{corpo}")));
        return $"t={t},v1={mac}";
    }
}
