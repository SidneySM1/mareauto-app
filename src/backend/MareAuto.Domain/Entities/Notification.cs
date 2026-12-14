using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Linha do sino in-app (DOMINIO §2.14; MSG-07). <see cref="Link"/> é OBRIGATÓRIO: notificação sem
/// para onde ir é notificação inútil. Não lida com a mesma <see cref="DedupeKey"/> é ATUALIZADA
/// (corpo e data), não duplicada — MSG-05 item 5.
/// </summary>
public class Notification : TenantEntity
{
    public Guid UserId { get; set; }
    public string EventKey { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public NotificationSeverity Severity { get; set; } = NotificationSeverity.Info;

    /// <summary>Ex.: <c>ServiceOrder</c>, <c>Quote</c>, <c>Customer</c>.</summary>
    public string? EntityType { get; set; }
    public Guid? EntityId { get; set; }

    /// <summary>Deep link relativo do front (ex.: <c>/os/{id}</c>, <c>/mensagens?aba=fila</c>).</summary>
    public string Link { get; set; } = string.Empty;

    public string DedupeKey { get; set; } = string.Empty;
    public DateTime? ReadAt { get; set; }

    /// <summary>
    /// Quando o <c>PushWorker</c> já tratou esta linha — inclusive quando NÃO havia aparelho inscrito
    /// ou o envio falhou. É marca de "já passou por aqui", não de entrega: o carimbo existe para o
    /// worker não repescar a mesma notificação a cada tique.
    ///
    /// <para>
    /// <b>Não volta a ser nulo quando a notificação é reaproveitada.</b> O despachante ATUALIZA a
    /// linha não lida de mesma <c>DedupeKey</c> (corpo e data) em vez de criar outra — era tentador
    /// limpar este campo junto para o aparelho apitar de novo, e é exatamente o que o dedupe existe
    /// para evitar: três peças chegando em dez minutos virariam três apitos sobre a mesma OS. O sino
    /// já sobe para o topo da lista; um apito por notificação basta.
    /// </para>
    /// </summary>
    public DateTime? PushEnviadoEm { get; set; }

    public bool Lida => ReadAt is not null;
}
