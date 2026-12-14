using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Fila de saída (DOMINIO §2.14; NOTIFICACOES §0 item 1: NENHUM endpoint fala com a uazapi — tudo
/// passa por aqui e só o <c>OutboxWorker</c> envia). Guarda o texto já renderizado, a janela
/// (<see cref="ScheduledFor"/>), o motivo de não ter saído (<see cref="SuppressedReason"/>), as
/// tentativas e o id do provedor, que é o que a tela da Fila mostra.
/// </summary>
public class OutboxMessage : TenantEntity
{
    public OutboxChannel Channel { get; set; } = OutboxChannel.WhatsAppText;

    /// <summary>E.164 sem <c>+</c>, JID <c>…@g.us</c> ou e-mail.</summary>
    public string Destination { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;

    public string? MediaUrl { get; set; }
    /// <summary><c>image|document|video|audio</c> (uazapi).</summary>
    public string? MediaType { get; set; }
    public string? MediaName { get; set; }

    public string EventKey { get; set; } = string.Empty;
    public string? EntityType { get; set; }
    public Guid? EntityId { get; set; }
    public Guid? CustomerId { get; set; }
    public Guid? TemplateId { get; set; }

    /// <summary>
    /// Os valores das variáveis do template, EM ORDEM, como JSON (<c>["Ana","Civic","#91"]</c>).
    /// Nulo quando o envio não é por template.
    /// </summary>
    /// <remarks>
    /// Existe porque <see cref="Body"/> guarda o texto JÁ RENDERIZADO, e da Cloud API da Meta a
    /// gente não manda texto: manda o nome do template aprovado mais os parâmetros, que ela
    /// substitui do lado dela. Do texto pronto não há como extrair os valores de volta — "Oi,
    /// Ana!" não diz onde acabava a variável.
    ///
    /// Quem preenche é o <c>NotificationDispatcher</c>, no mesmo ponto em que renderiza o corpo,
    /// porque é ali que o dicionário de variáveis ainda existe. Depois dali, a informação some.
    ///
    /// O <see cref="Body"/> CONTINUA sendo gravado: é o que a uazapi envia, é o que a tela de
    /// Mensagens mostra na prévia, e é o que sobra de legível quando alguém for entender, meses
    /// depois, o que o cliente recebeu.
    /// </remarks>
    public string? TemplateParamsJson { get; set; }

    /// <summary>
    /// O sufixo do botão de URL do template da Meta — para os 11 templates que têm um. Nulo nos
    /// outros 18 e em todo envio que não é por template.
    /// </summary>
    /// <remarks>
    /// Existe pelo mesmo motivo de <see cref="TemplateParamsJson"/>, e a falta dele custou 10 dos 28
    /// templates: o botão "Acompanhar" dos templates aprovados é <c>https://…/p/os/{{1}}</c>, e esse
    /// <c>{{1}}</c> é VARIÁVEL DO BOTÃO, não do corpo — não sai em <c>TemplateParamsJson</c>, que é
    /// só o corpo. Sem ele, <c>MetaWhatsAppSender.Impedimento</c> recusa a mensagem ANTES de sair da
    /// máquina ("tem botão de link e o token do endereço não veio") e a linha morre em
    /// <c>Failed</c> — foi o que aconteceu com <c>service_order.checked_in</c> em 13/12/2026.
    ///
    /// O valor é o TOKEN, não a URL: o template já tem o endereço fixo até <c>/p/os/</c> e a Meta
    /// concatena. Mandar a URL inteira produziria <c>…/p/os/https://…</c>.
    ///
    /// Quem preenche é o <c>NotificationDispatcher</c>, extraindo do <c>os.link</c> que ele já
    /// monta para o corpo — mesma fonte, mesmo instante, sem consulta nova.
    /// </remarks>
    public string? TemplateButtonParam { get; set; }

    /// <summary>Conta no teto semanal e exige opt-in (NOTIFICACOES §0 item 2).</summary>
    public bool IsMarketing { get; set; }

    public string DedupeKey { get; set; } = string.Empty;

    /// <summary>Quando pode sair (próxima abertura da janela). O worker só pesca <c>&lt;= now</c>.</summary>
    public DateTime ScheduledFor { get; set; } = DateTime.UtcNow;

    public OutboxStatus Status { get; set; } = OutboxStatus.Pending;
    public SuppressedReason? SuppressedReason { get; set; }

    public int Attempts { get; set; }
    public DateTime? NextAttemptAt { get; set; }
    public string? LastError { get; set; }
    public string? ProviderMessageId { get; set; }
    public DateTime? SentAt { get; set; }
    public Guid? CreatedByUserId { get; set; }

    /// <summary>Header <c>Idempotency-Key</c> do envio avulso (API §0; 24 h) — nulo nos automáticos.</summary>
    public string? IdempotencyKey { get; set; }

    /// <summary>Esperando a janela abrir (contador "aguardando janela" da tela da Fila).</summary>
    public bool AguardandoJanela(DateTime agoraUtc) =>
        Status is OutboxStatus.Pending && ScheduledFor > agoraUtc;

    /// <summary>Estados que o worker pesca.</summary>
    public static readonly OutboxStatus[] StatusEnviaveis = [OutboxStatus.Pending, OutboxStatus.Retry];

    /// <summary>Estados que já ocuparam a vaga do dedupe (tentado, saindo ou enviado).</summary>
    public static readonly OutboxStatus[] StatusQueContamParaDedupe =
        [OutboxStatus.Pending, OutboxStatus.Sending, OutboxStatus.Sent, OutboxStatus.Retry, OutboxStatus.Failed];

    /// <summary>
    /// Atrasos de retry de NOTIFICACOES §7-e, na ordem: depois da 1ª falha +1 min, da 2ª +5 min,
    /// da 3ª +30 min. Índice = <c>Attempts - 1</c>.
    /// </summary>
    public static readonly TimeSpan[] AtrasosDeRetry =
        [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30)];

    /// <summary>
    /// Envios no total: 1 imediato + as 3 retentativas de <see cref="AtrasosDeRetry"/>. A 4ª falha é
    /// definitiva (<c>Failed</c> + <c>integration.send_failed</c>) — é o que MSG-06 chama de
    /// "falhou após 3 tentativas".
    /// </summary>
    public const int MaxTentativas = 4;
}
