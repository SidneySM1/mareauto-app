using MareAuto.Infrastructure.Services.Messaging;
using Microsoft.Extensions.Configuration;

namespace MareAuto.Infrastructure.Services.Integrations;

/// <summary>
/// <c>tenantKey</c> da URL do webhook de entrada da uazapi (API §15.4), para a tela de Integrações
/// exibir e rotacionar a URL. O card de WhatsApp mostra o endereço e
/// <c>POST /api/integracoes/uazapi/webhook/rotacionar</c> incrementa a versão, invalidando o antigo.
/// </summary>
/// <remarks>
/// ── POR QUE ISTO VIROU UM ADAPTADOR (integração, 06/12/2026) ────────────────
///
/// Os módulos <c>integracoes</c> e <c>mensagens</c> foram escritos em paralelo e cada um implementou
/// esta chave por conta própria, com o MESMO formato declarado
/// (<c>slug-12 chars de HMAC-SHA256("webhook‖tenantId‖versão")</c>) e dois detalhes diferentes: aqui o
/// id ia sem hífens e em Base64Url, lá com hífens e em hexadecimal.
///
/// O resultado seria o pior tipo de defeito: a tela mostraria uma URL de aparência perfeita que o
/// endpoint do webhook recusaria em silêncio, e ninguém ligaria uma coisa à outra — a mensagem do
/// cliente simplesmente não chegaria.
///
/// Quem VALIDA é o dono do algoritmo: o endpoint <c>POST /api/webhooks/uazapi/{tenantKey}</c> é do
/// módulo <c>mensagens</c>. Então este arquivo deixou de ter algoritmo e passou a delegar para
/// <see cref="WebhookTenantKey"/>. Os dois chamadores em <c>IntegracoesEndpoints</c> continuam iguais.
/// </remarks>
public static class ChaveDeWebhookDoTenant
{
    public static string Montar(IConfiguration cfg, string slug, Guid tenantId, int versao) =>
        new WebhookTenantKey(cfg).Gerar(slug, tenantId, versao);

    /// <summary>Compara em tempo constante; <c>false</c> para formato estranho (nunca lança).</summary>
    public static bool Confere(IConfiguration cfg, string? tenantKey, string slug, Guid tenantId, int versao) =>
        new WebhookTenantKey(cfg).Conferir(tenantKey, slug, tenantId, versao);

    /// <summary>URL completa a exibir no card (precisa da base pública da API).</summary>
    public static string Url(IConfiguration cfg, string slug, Guid tenantId, int versao)
    {
        var baseApi = (cfg["App:PublicApiBaseUrl"] ?? cfg["App:BaseUrl"] ?? string.Empty).TrimEnd('/');
        return $"{baseApi}/api/webhooks/uazapi/{Montar(cfg, slug, tenantId, versao)}";
    }

    /// <summary>
    /// URL do webhook da <b>Meta</b> (Cloud API). Mesma chave assinada da uazapi de propósito: é o
    /// mesmo assunto — mensagem recebida daquela oficina —, e a rota muda porque o FORMATO do
    /// corpo muda.
    /// </summary>
    /// <remarks>
    /// Esta URL vai para dois lugares diferentes, e vale saber qual é qual:
    ///   · no painel da Meta, quando o número for exclusivo da oficina;
    ///   · na configuração do KORYUM (<c>MareAuto:WebhookUrl</c>), quando o número for
    ///     compartilhado — porque aí quem a Meta chama é o Koryum, que repassa o corpo cru com a
    ///     assinatura original para cá.
    /// </remarks>
    public static string UrlDaMeta(IConfiguration cfg, string slug, Guid tenantId, int versao)
    {
        var baseApi = (cfg["App:PublicApiBaseUrl"] ?? cfg["App:BaseUrl"] ?? string.Empty).TrimEnd('/');
        return $"{baseApi}/api/webhooks/meta/{Montar(cfg, slug, tenantId, versao)}";
    }

    /// <summary>
    /// URL do webhook de PIX para colar no painel do Asaas ou do Stripe. Chave DERIVADA SEPARADA
    /// (<c>PagamentoWebhookTenantKey</c>): a do WhatsApp fica em painel de terceiro e em prints, e não pode
    /// servir para disparar baixa de pagamento.
    /// </summary>
    public static string UrlDePagamentos(IConfiguration cfg, string provedor, string slug, Guid tenantId, int versao)
    {
        var baseApi = (cfg["App:PublicApiBaseUrl"] ?? cfg["App:BaseUrl"] ?? string.Empty).TrimEnd('/');
        var chave = new Finance.PagamentoWebhookTenantKey(cfg).Gerar(slug, tenantId, versao);
        return $"{baseApi}/api/webhooks/pagamentos/{provedor}/{chave}";
    }
}
