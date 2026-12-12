using System.Text.Json.Serialization;
using MareAuto.Domain.Abstractions;

namespace MareAuto.Infrastructure.Services.Integrations;

/// <summary>
/// Metadados dos 11 cards de integração (INTEGRACOES §0; PLANO §6 decisão 40): rótulo, dica,
/// quais campos são segredo e se já está disponível ou é "em breve". Fonte única para o
/// <c>GET /api/integracoes</c>, para a validação do <c>PUT</c> e para o seed.
/// <c>CamposUrl</c> são os campos de configuração que precisam ser URL https pública.
/// </summary>
public sealed record ProviderInfo(
    string Provider,
    string Rotulo,
    string Hint,
    IReadOnlyList<string> CamposSecretos,
    bool Disponivel,
    IReadOnlyList<string> CamposUrl);

public static class ProvedoresDeIntegracao
{
    public static readonly IReadOnlyList<ProviderInfo> Todos =
    [
        new(IntegrationProviders.Uazapi, "WhatsApp (uazapi)",
            "WhatsApp por sessão: o número da oficina pareado por QR Code na sua instância uazapi.",
            ["token"], true, ["baseUrl"]),

        new(IntegrationProviders.KyLlm, "IA (KyLLM)",
            "Textos do Radar, diagnóstico, sugestão de itens e redação de mensagens. Sem IA tudo continua funcionando por regras.",
            ["apiKey"], true, ["baseUrl"]),

        new(IntegrationProviders.Plate, "Consulta de placa",
            "Preenche marca, modelo, ano e cor pela placa na Nova entrada. Serviço pago e opcional.",
            ["token", "bearerToken", "deviceToken"], true, []),

        new(IntegrationProviders.Fipe, "Tabela FIPE",
            "Marca, modelo, ano e valor de referência. Funciona sem chave.",
            ["subscriptionToken"], true, []),

        new(IntegrationProviders.Images, "Imagens e logos de veículo",
            "Prévia do modelo pela Wikipedia e bandeira da marca, servidas pelo próprio sistema.",
            [], true, []),

        new(IntegrationProviders.Pix, "Pagamentos online",
            "PIX, cartão de crédito e boleto. Sem intermediário sai só o QR do PIX e a conciliação é manual; "
            + "com Asaas ou Stripe a oficina cobra pelos três meios e a baixa é automática quando o dinheiro cai.",
            ["asaasApiKey", "asaasWebhookToken", "stripeSecretKey", "stripeWebhookSecret"], true, []),

        new(IntegrationProviders.Storage, "Armazenamento de arquivos",
            "Onde ficam as fotos e os documentos: no disco do servidor ou num bucket compatível com S3.",
            ["accessKey", "secretKey"], true, ["endpoint", "publicBaseUrl"]),

        new(IntegrationProviders.Email, "E-mail (SMTP)",
            "Convite da equipe, recuperação de senha e alertas críticos por e-mail.",
            ["senha"], true, []),

        new(IntegrationProviders.Webhooks, "Webhooks de saída",
            "Avisa outro sistema quando algo acontece na oficina, com assinatura HMAC-SHA256.",
            ["secret"], true, ["url"]),

        new(IntegrationProviders.WebPush, "Notificações no navegador",
            "Avisos no celular do mecânico sem abrir o sistema. Em breve.",
            [], false, []),

        new(IntegrationProviders.Fiscal, "Nota fiscal",
            "Emissão integrada ainda não entra. Por ora os campos da nota são preenchidos à mão na OS (número, série, link).",
            [], false, []),
    ];

    private static readonly Dictionary<string, ProviderInfo> PorChave =
        Todos.ToDictionary(p => p.Provider, StringComparer.OrdinalIgnoreCase);

    public static ProviderInfo? Buscar(string? provider) =>
        provider is not null && PorChave.TryGetValue(provider, out var p) ? p : null;

    public static bool Existe(string? provider) => Buscar(provider) is not null;

    public static string Rotulo(string provider) => Buscar(provider)?.Rotulo ?? provider;
}

// ───────────────────────── Configurações por provedor ─────────────────────────
// Classes com setters e valores padrão: o PUT substitui campo a campo e o GET devolve como estão.
// JsonPropertyName não é necessário — o reader usa PropertyNameCaseInsensitive + camelCase.

/// <summary>uazapi (INTEGRACOES §1). <c>webhookUrl</c> e <c>pairedNumber</c> são somente leitura (não vêm do PUT).</summary>
public sealed class UazapiConfig
{
    public string? BaseUrl { get; set; }
    public string? GrupoJid { get; set; }
    public int DelayMinMs { get; set; } = 2000;
    public int DelayMaxMs { get; set; } = 4000;
    public int MaxPorMinuto { get; set; } = 20;
}

public sealed class UazapiSecrets
{
    /// <summary>Token da INSTÂNCIA (o <c>admintoken</c> do servidor não é aceito).</summary>
    public string? Token { get; set; }
}

/// <summary>KyLLM (IA.md §0).</summary>
public sealed class KyLlmConfig
{
    public string? BaseUrl { get; set; }
    public string ModeloPadrao { get; set; } = "kyllm-rapido";
    public string ModeloAvancado { get; set; } = "kyllm-avancado";
    public KyLlmUsos Usos { get; set; } = new();

    public const string BaseUrlPadrao = "https://tubzywibnielhcjeswww.supabase.co/functions/v1/kyllm/v1";

    public string BaseUrlEfetiva => string.IsNullOrWhiteSpace(BaseUrl) ? BaseUrlPadrao : BaseUrl.Trim();
}

/// <summary>Toggle por caso de uso (IA.md §0): desligado = fallback direto, sem chamada.</summary>
public sealed class KyLlmUsos
{
    public bool Radar { get; set; } = true;
    public bool Diagnostico { get; set; } = true;
    public bool Orcamento { get; set; } = true;
    public bool Mensagens { get; set; } = true;
    public bool Pesquisa { get; set; } = true;
    public bool Plano { get; set; }
}

public sealed class KyLlmSecrets
{
    public string? ApiKey { get; set; }

    /// <summary>Chave de teste (<c>kyllm_test_…</c>): resposta fixa, sem gastar crédito.</summary>
    [JsonIgnore]
    public bool EhChaveDeTeste => ApiKey?.StartsWith("kyllm_test_", StringComparison.Ordinal) == true;
}

/// <summary>Consulta de placa (INTEGRACOES §3).</summary>
public sealed class PlateConfig
{
    public string Provedor { get; set; } = "none";
    public int? QuotaMensal { get; set; }
    public int TimeoutSegundos { get; set; } = 12;
}

public sealed class PlateSecrets
{
    /// <summary>apiplacas.</summary>
    public string? Token { get; set; }
    /// <summary>apibrasil.</summary>
    public string? BearerToken { get; set; }
    public string? DeviceToken { get; set; }
}

public sealed class FipeConfig
{
    public bool Enabled { get; set; } = true;
    public int CacheHoras { get; set; } = 24;
}

public sealed class FipeSecrets
{
    /// <summary>Header <c>X-Subscription-Token</c> do Parallelum (opcional).</summary>
    public string? SubscriptionToken { get; set; }
}

public sealed class ImagesConfig
{
    public bool Enabled { get; set; } = true;
    public string[] Idiomas { get; set; } = ["pt", "en"];
    public int ThumbSize { get; set; } = 800;
    public int CacheDias { get; set; } = 30;
    public string UserAgent { get; set; } = "MareAuto/1.0 (contato@mareauto.local)";
}

/// <summary>
/// Pagamentos online (INTEGRACOES §7): PIX estático, ou Asaas/Stripe cobrando PIX, cartão e boleto.
/// A chave PIX é pública por natureza — não é segredo, e por isso aparece à vista no card. As chaves
/// de API do Asaas e do Stripe são segredo e vivem em <see cref="PixSecrets"/>.
///
/// A chave da linha de integração continua <c>"pix"</c> (<c>IntegrationProviders.Pix</c>) porque já
/// está gravada no banco e no seed; o card mudou de nome, o identificador não. Trocar exigiria
/// migração de dado para ganhar só clareza interna — está anotado em NOTAS-INTEGRADOR.
/// </summary>
public sealed class PixConfig
{
    /// <summary><c>estatico</c> (padrão), <c>asaas</c> ou <c>stripe</c> — ver <c>PaymentProvider</c>.</summary>
    public string Provedor { get; set; } = "estatico";

    public string? Chave { get; set; }
    public string? NomeRecebedor { get; set; }
    public string? Cidade { get; set; }
    public bool GerarComValor { get; set; } = true;

    /// <summary>Ambiente de testes do provedor (sandbox do Asaas, chave <c>sk_test_</c> do Stripe).</summary>
    public bool Sandbox { get; set; }

    /// <summary>
    /// Validade do QR/boleto. Uma hora para PIX: tempo de o cliente abrir o app do banco sem que o
    /// código fique válido no dia seguinte, quando o saldo já pode ter sido pago de outra forma.
    /// </summary>
    public int ExpiraMinutos { get; set; } = 60;

    /// <summary>
    /// Meios que a oficina quer oferecer pelo intermediário: <c>Pix</c>, <c>Credit</c>, <c>Boleto</c>.
    /// A oficina desliga o que não quer (cartão tem tarifa bem maior que PIX, e boleto demora dias a
    /// compensar); o que ficar aqui é o que aparece no balcão.
    /// </summary>
    public string[] Metodos { get; set; } = ["Pix", "Credit", "Boleto"];

    /// <summary>Teto de parcelas no cartão (1–12). Acima disso a tarifa come o serviço.</summary>
    public int MaxParcelas { get; set; } = 6;

    /// <summary>
    /// Deixar o cliente escolher o meio na página do provedor, em vez de a oficina escolher. Útil
    /// para mandar um link só por WhatsApp — e é o padrão quando a cobrança não é no balcão.
    /// </summary>
    public bool PermitirClienteEscolher { get; set; } = true;
}

/// <summary>
/// Segredos do PIX com intermediário. Nunca saem da máquina da oficina: o <c>GET /api/integracoes</c>
/// devolve só o resumo mascarado, como todo segredo (INTEGRACOES §1).
/// </summary>
public sealed class PixSecrets
{
    /// <summary>Chave de API do Asaas (header <c>access_token</c>).</summary>
    public string? AsaasApiKey { get; set; }

    /// <summary>
    /// Token que o Asaas devolve no header <c>asaas-access-token</c> de cada webhook — é o que
    /// separa um aviso de pagamento do provedor de um POST de qualquer um na internet.
    /// </summary>
    public string? AsaasWebhookToken { get; set; }

    /// <summary>Chave secreta do Stripe (<c>sk_live_…</c> / <c>sk_test_…</c>).</summary>
    public string? StripeSecretKey { get; set; }

    /// <summary>Segredo do endpoint de webhook do Stripe (<c>whsec_…</c>), para conferir a assinatura.</summary>
    public string? StripeWebhookSecret { get; set; }
}

public sealed class StorageConfig
{
    /// <summary><c>Local</c> ou <c>S3</c>.</summary>
    public string Provider { get; set; } = "Local";
    public int MaxUploadMb { get; set; } = 10;
    public string? Bucket { get; set; }
    public string? Endpoint { get; set; }
    public string? Region { get; set; }
    public string? PublicBaseUrl { get; set; }
}

public sealed class StorageSecrets
{
    public string? AccessKey { get; set; }
    public string? SecretKey { get; set; }
}

public sealed class EmailConfig
{
    public string? Host { get; set; }
    public int Porta { get; set; } = 587;
    public bool Tls { get; set; } = true;
    public string? Usuario { get; set; }
    public string? Remetente { get; set; }
}

public sealed class EmailSecrets
{
    public string? Senha { get; set; }
}

public sealed class WebhooksConfig
{
    public string? Url { get; set; }
    public string[] Eventos { get; set; } = [];
    public bool Ativo { get; set; }
}

public sealed class WebhooksSecrets
{
    public string? Secret { get; set; }
}

/// <summary>Providers sem configuração própria (fiscal, webpush) — mantém a linha existindo.</summary>
public sealed class ConfigVazia;

public sealed class SegredosVazios;

// ───────────────────────── WhatsApp Cloud API (Meta) ─────────────────────────
// Acrescentado pelo cliente da Meta (INTEGRACOES §1-b). CONVIVE com a uazapi: a Cloud API não
// envia para GRUPO, então o canal de grupo e o de equipe continuam na uazapi. O que migra é a
// mensagem para o CLIENTE — e lá toda mensagem iniciada pela oficina exige template aprovado.

/// <summary>
/// Configuração não secreta da Cloud API. <see cref="PhoneNumberId"/> é o id do número de
/// telefone (o que vai no caminho do <c>POST .../messages</c>), não o telefone em si.
/// </summary>
public sealed class MetaConfig
{
    /// <summary>Versão usada quando a oficina não informa nada. Subir isto é decisão consciente.</summary>
    public const string ApiVersionPadrao = "v21.0";

    /// <summary>
    /// <c>phone_number_id</c> do WhatsApp Manager — só dígitos. É o que identifica o remetente;
    /// sem ele não existe envio.
    /// </summary>
    public string? PhoneNumberId { get; set; }

    /// <summary>
    /// Id da conta (WABA). OPCIONAL para enviar: só é necessário para administrar template
    /// (<c>POST /{waba-id}/message_templates</c>). Fica guardado aqui para a tela de Integrações
    /// mostrar de qual conta é o número, e para quando a submissão dos 28 templates for feita.
    /// </summary>
    public string? WabaId { get; set; }

    public string ApiVersion { get; set; } = ApiVersionPadrao;

    /// <summary>
    /// A versão a usar de fato: vazio ou fora do formato <c>v{maior}.{menor}</c> cai no padrão.
    /// A validação não é preciosismo — este valor entra no CAMINHO da URL, e texto livre ali
    /// viraria um jeito de a configuração apontar o cliente para outra rota da Graph API.
    /// </summary>
    public string VersaoEfetiva => global::MareAuto.Infrastructure.Services.Meta.MetaCloudClient.VersaoValida(ApiVersion);
}

/// <summary>
/// Segredos da Cloud API — decifrados pelo mesmo caminho da uazapi (<c>IntegrationSettingsReader</c>)
/// e nunca devolvidos pelo <c>GET /api/integracoes</c>, que mostra só o resumo mascarado.
/// </summary>
public sealed class MetaSecrets
{
    /// <summary>
    /// Token de acesso do app/usuário de sistema (<c>Authorization: Bearer</c>). Token de usuário
    /// de sistema não expira; token temporário do painel expira em 24 h e devolve 401 — é o erro
    /// de configuração mais comum aqui, e por isso não se repete o envio.
    /// </summary>
    public string? Token { get; set; }

    /// <summary>
    /// <c>App Secret</c>, usado só para conferir a assinatura <c>X-Hub-Signature-256</c> dos
    /// webhooks de entrada. Não participa de nenhum envio; mora aqui porque é segredo do mesmo
    /// provedor.
    /// </summary>
    public string? AppSecret { get; set; }

    /// <summary>
    /// O token que a Meta devolve no <c>GET</c> de verificação do webhook. Segredo e não
    /// configuração: quem o conhece consegue fazer a Meta aceitar uma URL de webhook como sendo
    /// desta oficina.
    /// </summary>
    public string? WebhookVerifyToken { get; set; }
}
