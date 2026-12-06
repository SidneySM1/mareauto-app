using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Preferência de notificação por usuário e evento (DOMINIO §2.14) — **P2**: a entidade existe e a
/// tabela nasce com a migration, mas nenhuma tela ainda escreve nela. O despachante já consulta:
/// sem linha, vale a <c>NotificationRule</c> do tenant.
/// <c>UX(TenantId, UserId, EventKey)</c>.
/// </summary>
public class UserNotificationPreference : TenantEntity
{
    public Guid UserId { get; set; }
    public string EventKey { get; set; } = string.Empty;
    public bool InApp { get; set; } = true;
    public bool WhatsApp { get; set; } = true;

    /// <summary>Silêncio próprio do usuário (fuso do tenant); nulo = só a janela da regra vale.</summary>
    public TimeOnly? QuietStart { get; set; }
    public TimeOnly? QuietEnd { get; set; }
}
