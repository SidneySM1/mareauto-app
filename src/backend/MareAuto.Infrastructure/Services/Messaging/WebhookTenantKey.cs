using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace MareAuto.Infrastructure.Services.Messaging;

/// <summary>
/// <c>tenantKey</c> do webhook da uazapi (API §15.4):
/// <c>Tenant.Slug + "-" + 12 chars de HMAC-SHA256(chave, "webhook‖tenantId‖PublicTokenVersion")</c>.
/// A chave HMAC é derivada (HKDF) de <c>PublicLinks:Secret</c> ou, na falta, de <c>Encryption:Key</c> —
/// mesma origem dos links públicos, com sal próprio.
///
/// Incrementar <c>Tenant.PublicTokenVersion</c> troca a URL (é o que
/// <c>POST /api/integracoes/uazapi/webhook/rotacionar</c> faz, no módulo <c>integracoes</c> — que
/// monta a URL exibida no card do WhatsApp com <see cref="Gerar"/>).
/// </summary>
public class WebhookTenantKey
{
    private const int CharsDoHmac = 12;
    private static readonly char[] Base32 = "abcdefghijkmnopqrstuvwxyz23456789".ToCharArray();

    private readonly byte[] _chave;

    // `is { Length: > 0 }` e não `??`: no appsettings a chave costuma existir VAZIA, e `??` só cai na
    // alternativa quando é nula. Mesmo defeito que derrubou o PublicLinkTokens na integração.
    public WebhookTenantKey(IConfiguration cfg)
        : this(cfg["PublicLinks:Secret"] is { Length: > 0 } proprio ? proprio : cfg["Encryption:Key"]) { }

    public WebhookTenantKey(string? segredo) : this(segredo, "uazapi") { }

    /// <summary>
    /// <paramref name="info"/> é o rótulo do HKDF: chaves derivadas com <c>info</c> diferente são
    /// INDEPENDENTES. É o que faz a URL do webhook de WhatsApp vazada não servir para dar baixa num
    /// pagamento — cada finalidade tem a sua (ver <c>PagamentoWebhookTenantKey</c>).
    /// </summary>
    protected WebhookTenantKey(string? segredo, string info)
    {
        if (string.IsNullOrWhiteSpace(segredo) || segredo.Length < 32)
            throw new InvalidOperationException(
                "PublicLinks:Secret (ou Encryption:Key) precisa ter pelo menos 32 caracteres para assinar a URL do webhook.");

        _chave = HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(segredo), 32,
            salt: "mare-auto-webhook"u8.ToArray(), info: Encoding.UTF8.GetBytes(info));
    }

    public string Gerar(string slug, Guid tenantId, int publicTokenVersion) =>
        $"{slug}-{Assinatura(tenantId, publicTokenVersion)}";

    /// <summary>
    /// Confere a chave recebida na URL contra um tenant. Comparação em tempo fixo: a URL é anônima e
    /// a resposta é sempre 200, então nem o tempo deve contar se acertou.
    /// </summary>
    public bool Conferir(string? tenantKey, string slug, Guid tenantId, int publicTokenVersion)
    {
        if (string.IsNullOrWhiteSpace(tenantKey)) return false;
        var esperado = Gerar(slug, tenantId, publicTokenVersion);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(tenantKey.Trim()), Encoding.UTF8.GetBytes(esperado));
    }

    /// <summary>Parte antes do último <c>-</c>: o slug, para encontrar o tenant sem varrer a tabela.</summary>
    public static string? SlugDe(string? tenantKey)
    {
        if (string.IsNullOrWhiteSpace(tenantKey)) return null;
        var corte = tenantKey.LastIndexOf('-');
        return corte <= 0 ? null : tenantKey[..corte];
    }

    private string Assinatura(Guid tenantId, int versao)
    {
        var mac = HMACSHA256.HashData(_chave, Encoding.UTF8.GetBytes($"webhook‖{tenantId}‖{versao}"));
        var sb = new StringBuilder(CharsDoHmac);
        for (var i = 0; i < CharsDoHmac; i++)
            sb.Append(Base32[mac[i] % Base32.Length]);
        return sb.ToString();
    }
}
