using Microsoft.Extensions.Configuration;

namespace MareAuto.Infrastructure.Services.Meta;

/// <summary>
/// Credenciais da <b>WhatsApp Cloud API</b> (Meta), lidas do AMBIENTE — seção <c>Meta</c> do
/// <c>IConfiguration</c>, portanto <c>Meta__PhoneNumberId</c>, <c>Meta__Token</c>… nas variáveis do
/// contêiner.
///
/// <para>
/// <b>Por que não é integração por tenant.</b> O número do WhatsApp oficial é <b>da plataforma</b>,
/// não da oficina: é o mesmo número para todos os tenants, com os templates aprovados uma única vez
/// na conta da Meta de quem hospeda o sistema. Configurar isso pede id de número, token de usuário
/// de sistema, app secret e verify token — ninguém numa oficina mecânica faz isso, e por isso a Meta
/// <b>não tem card</b> na tela de Integrações (ver <c>ProvedoresDeIntegracao</c>). Quem continua por
/// tenant é a <b>uazapi</b>: ali a sessão e o grupo do WhatsApp são de cada oficina.
/// </para>
///
/// <para>
/// Como é da plataforma, <b>esta classe não recebe <c>tenantId</c></b> e é registrada como
/// <c>Singleton</c>: a resposta é a mesma para qualquer requisição, e não há nada a decifrar nem a
/// invalidar em cache.
/// </para>
/// </summary>
public sealed class ConfiguracaoDaMeta
{
    /// <summary>Seção do <c>IConfiguration</c> (<c>Meta__*</c> por variável de ambiente).</summary>
    public const string Secao = "Meta";

    /// <summary>Versão usada quando o ambiente não informa nada. Subir isto é decisão consciente.</summary>
    public const string ApiVersionPadrao = "v21.0";

    // Os nomes das chaves ficam em constante porque são contrato com o compose e com o .env: quem
    // renomear uma delas aqui tem de renomear lá, e a mensagem de erro do envio cita este nome.
    public const string ChavePhoneNumberId = Secao + ":PhoneNumberId";
    public const string ChaveWabaId = Secao + ":WabaId";
    public const string ChaveApiVersion = Secao + ":ApiVersion";
    public const string ChaveToken = Secao + ":Token";
    public const string ChaveAppSecret = Secao + ":AppSecret";
    public const string ChaveWebhookVerifyToken = Secao + ":WebhookVerifyToken";

    /// <summary>Apelido aceito de <see cref="ChaveWebhookVerifyToken"/>, para quem escrever o nome curto.</summary>
    public const string ChaveVerifyToken = Secao + ":VerifyToken";

    public ConfiguracaoDaMeta(IConfiguration cfg)
    {
        PhoneNumberId = Valor(cfg, ChavePhoneNumberId);
        WabaId = Valor(cfg, ChaveWabaId);
        ApiVersion = MetaCloudClient.VersaoValida(Valor(cfg, ChaveApiVersion));
        Token = Valor(cfg, ChaveToken);
        AppSecret = Valor(cfg, ChaveAppSecret);
        WebhookVerifyToken = Valor(cfg, ChaveWebhookVerifyToken) ?? Valor(cfg, ChaveVerifyToken);
    }

    /// <summary>
    /// <c>phone_number_id</c> do WhatsApp Manager — só dígitos. É o que identifica o remetente e o
    /// que vai no caminho do <c>POST .../messages</c>; não é o telefone.
    /// </summary>
    public string? PhoneNumberId { get; }

    /// <summary>
    /// Id da conta (WABA). OPCIONAL para enviar: só serve para administrar template
    /// (<c>POST /{waba-id}/message_templates</c>). Por isso não entra em <see cref="Configurado"/> —
    /// exigi-lo deixaria o WhatsApp mudo por um campo que o caminho de envio nunca lê.
    /// </summary>
    public string? WabaId { get; }

    /// <summary>
    /// Versão da Graph API já validada (<c>v{maior}.{menor}</c>): valor estranho cai em
    /// <see cref="ApiVersionPadrao"/>. A validação não é preciosismo — este valor entra no CAMINHO
    /// da URL, e texto livre ali viraria um jeito de a configuração apontar o cliente para outra
    /// rota da Graph API.
    /// </summary>
    public string ApiVersion { get; }

    /// <summary>
    /// Token de acesso do usuário de sistema (<c>Authorization: Bearer</c>). Token de usuário de
    /// sistema não expira; token temporário do painel expira em 24 h e devolve 401 — é o erro de
    /// configuração mais comum aqui, e por isso o envio não se repete nele.
    /// </summary>
    public string? Token { get; }

    /// <summary>
    /// <c>App Secret</c> do app da Meta, usado só para conferir a assinatura
    /// <c>X-Hub-Signature-256</c> dos webhooks de entrada. Não participa de nenhum envio — e sem
    /// ele <b>nada</b> passa no webhook (ver <see cref="WebhookDaMeta.AssinaturaConfere(string?, ReadOnlySpan{byte}, string?)"/>).
    /// </summary>
    public string? AppSecret { get; }

    /// <summary>
    /// O token que a plataforma devolve no <c>GET</c> de verificação da URL do webhook. Lido de
    /// <see cref="ChaveWebhookVerifyToken"/> ou do apelido <see cref="ChaveVerifyToken"/>: a
    /// verificação não pode falhar por causa de qual dos dois nomes alguém usou no ambiente.
    /// </summary>
    public string? WebhookVerifyToken { get; }

    /// <summary>
    /// Dá para enviar: tem id do número e token. É o que o roteador consulta para mandar a mensagem
    /// do CLIENTE pela Meta — sem isso tudo continua saindo pela uazapi, e o sistema não fica mudo.
    /// </summary>
    public bool Configurado => PhoneNumberId is not null && Token is not null;

    /// <summary>Tem como conferir webhook de entrada (assinatura do corpo).</summary>
    public bool TemAppSecret => AppSecret is not null;

    /// <summary>
    /// O <see cref="PhoneNumberId"/> pronto para entrar na URL, ou o erro de configuração em
    /// português. Vazio e telefone no lugar do id são os dois enganos que acontecem de verdade.
    /// </summary>
    public string? PhoneNumberIdValido =>
        PhoneNumberId is { } id && id.Length is >= 5 and <= 32 && id.All(char.IsAsciiDigit) ? id : null;

    private static string? Valor(IConfiguration cfg, string chave)
    {
        var valor = cfg[chave];
        return string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
    }
}
