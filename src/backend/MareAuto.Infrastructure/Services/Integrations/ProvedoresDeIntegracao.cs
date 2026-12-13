using System.Text.Json.Serialization;
using MareAuto.Domain.Abstractions;

namespace MareAuto.Infrastructure.Services.Integrations;

/// <summary>
/// Metadados dos 9 cards de integração que a OFICINA configura (INTEGRACOES §0; PLANO §6 decisão
/// 40): rótulo, dica, quais campos são segredo e se já está disponível ou é "em breve". Fonte
/// única para o <c>GET /api/integracoes</c>, para a validação do <c>PUT</c> e para o seed.
/// <c>CamposUrl</c> são os campos de configuração que precisam ser URL https pública.
///
/// <para>
/// Três coisas que eram card e hoje são da PLATAFORMA, lidas do ambiente: a WhatsApp Cloud API da
/// Meta (12/12/2026) e, pelo mesmo motivo, o armazenamento de arquivos e o e-mail (13/12/2026).
/// O critério é sempre o mesmo — se configurar exige coisa que ninguém numa oficina mecânica faz
/// (criar usuário IAM com política de bucket, verificar domínio no SES, aprovar template na Meta),
/// então não é escolha da oficina: é trabalho de quem hospeda, e deixar o campo na tela só garante
/// que ele fique vazio e o sistema fique sem foto, sem e-mail e sem WhatsApp oficial.
/// </para>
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

        // A Meta (WhatsApp Cloud API) NÃO tem card aqui, e isso é decisão de produto: o número
        // oficial é da PLATAFORMA — o mesmo para todos os tenants, com os templates aprovados uma
        // vez na conta da Meta de quem hospeda. Configurar aquilo pede id de número, token de
        // usuário de sistema, app secret e verify token; ninguém numa oficina mecânica faz isso, e
        // não deveria nem ter a opção. Virou configuração de ambiente — ver `ConfiguracaoDaMeta`.
        // A constante `IntegrationProviders.Meta` continua existindo: é o nome do provedor para o
        // roteador de WhatsApp e para o log. Fora do catálogo, `PUT /api/integracoes/meta` responde
        // 404 e o provedor não aparece na listagem, que é exatamente o que se quer.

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

        // Não há card de ARMAZENAMENTO DE ARQUIVOS nem de E-MAIL (SMTP), e isso é decisão de
        // produto (13/12/2026), o mesmo caminho que a Meta tinha acabado de tomar.
        //
        // Apontar o armazenamento para um bucket pede criar usuário IAM e escrever política de
        // bucket; mandar e-mail pede domínio verificado no provedor (registro DNS, DKIM) para a
        // mensagem não cair no spam. Ninguém numa oficina mecânica faz nenhuma das duas — e
        // enquanto não fizesse, o campo ficaria vazio na tela e o sistema ficaria SEM FOTO e SEM
        // CONVITE DE EQUIPE, que é o pior resultado possível de oferecer a escolha.
        //
        // As duas passam a ser da PLATAFORMA, lidas do ambiente: `Storage:*` (quem monta é
        // `S3FileStorage.DaConfiguracao`, com o `LocalFileStorage` como padrão quando não há
        // bucket) e a seção de e-mail do servidor. Sem card, o `PUT /api/integracoes/storage`
        // responde 404 e nenhum dos dois aparece na listagem — que é exatamente o que se quer.
        //
        // Observação que vale registrar: o card de armazenamento NUNCA mandou no armazenamento de
        // verdade. A escolha Local/S3 já vinha do ambiente desde sempre (ver `IntegracoesModule`);
        // o formulário por oficina gravava um `ConfigJson` que nada lia. Tirá-lo da tela é também
        // parar de prometer um efeito que o clique não tinha.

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

// ───────────── Armazenamento de arquivos e e-mail: NÃO há classes aqui ─────────────
// Não existem `StorageConfig`/`StorageSecrets` nem `EmailConfig`/`EmailSecrets`, de propósito: as
// duas são configuração de PLATAFORMA e vivem no ambiente do servidor, como a Meta.
//
// Armazenamento: seção `Storage` (`Storage__Provider`, `Storage__Bucket`, `Storage__Endpoint`,
// `Storage__AccessKey`, `Storage__SecretKey`, `Storage__PublicBaseUrl`, `Storage__MaxUploadMb`) —
// quem lê é `S3FileStorage.DaConfiguracao`, e sem bucket completo fica o `LocalFileStorage`. Era
// daí que o armazenamento já vinha mesmo quando havia card; o `ConfigJson` por oficina era enfeite.
//
// E-mail: também do ambiente. Pedir bucket a uma oficina é pedir usuário IAM e política; pedir
// SMTP é pedir domínio verificado com DKIM. Nenhuma das duas é trabalho de quem conserta carro, e
// o resultado de oferecer a escolha era o sistema ficar sem foto e sem convite de equipe.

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
// Não há `MetaConfig`/`MetaSecrets` aqui, de propósito: a Cloud API é configuração de PLATAFORMA e
// mora em `Services/Meta/ConfiguracaoDaMeta.cs`, lida do ambiente (`Meta__PhoneNumberId`,
// `Meta__Token`, `Meta__AppSecret`, `Meta__WebhookVerifyToken`). Quem convive por tenant é a
// uazapi, que atende o GRUPO da oficina — a Cloud API não envia para grupo.
