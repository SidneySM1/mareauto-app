using MareAuto.Infrastructure.Services.Messaging;
using Microsoft.Extensions.Configuration;

namespace MareAuto.Infrastructure.Services.Finance;

/// <summary>
/// <c>tenantKey</c> da URL do webhook de pagamento (API §18.1), com o MESMO formato da do WhatsApp
/// (<c>slug-hmac12</c>) e chave DIFERENTE: o HKDF usa <c>info="pagamentos"</c>.
///
/// Por que não reaproveitar a chave do WhatsApp: a URL do webhook da uazapi é colada no painel de um
/// terceiro e trafega em prints, e-mails e grupos de suporte. Se fosse a mesma chave, quem a visse
/// poderia postar em <c>/api/webhooks/pagamentos/...</c> e disparar a baixa de pagamentos — dinheiro, não
/// mensagem. Chaves separadas limitam o estrago de um vazamento ao serviço que vazou.
///
/// Rotacionar <c>Tenant.PublicTokenVersion</c> troca as duas de uma vez, o que é o comportamento
/// desejado: a rotação existe para o caso de vazamento.
/// </summary>
public sealed class PagamentoWebhookTenantKey : WebhookTenantKey
{
    public PagamentoWebhookTenantKey(IConfiguration cfg)
        : base(cfg["PublicLinks:Secret"] is { Length: > 0 } proprio ? proprio : cfg["Encryption:Key"], "pagamentos") { }

    public PagamentoWebhookTenantKey(string? segredo) : base(segredo, "pagamentos") { }
}
