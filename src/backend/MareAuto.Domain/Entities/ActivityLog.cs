using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Trilha de auditoria append-only (DOMINIO §2.1; FUN-05). <see cref="Highlight"/> marca alterações
/// de preço após aprovação, exclusões, reaberturas e reversões. Segredos nunca entram em <see cref="ChangesJson"/>.
/// </summary>
public class ActivityLog : TenantEntity
{
    public string EntityType { get; set; } = string.Empty;
    public Guid EntityId { get; set; }
    public string Action { get; set; } = string.Empty;
    public Guid? ActorId { get; set; }
    /// <summary>Nome do ator na hora (não muda se o usuário for renomeado); "Sistema" para workers, "Cliente" para links públicos.</summary>
    public string ActorName { get; set; } = string.Empty;
    /// <summary>jsonb com antes/depois dos campos alterados.</summary>
    public string? ChangesJson { get; set; }
    public bool Highlight { get; set; }
    public string? Ip { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
}
