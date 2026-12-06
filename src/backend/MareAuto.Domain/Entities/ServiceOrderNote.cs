using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Recado na OS (DOMINIO §2.6; OS-08). <see cref="Visibility"/> decide se o texto aparece no link
/// público do cliente (<c>Customer</c>) ou só para a equipe (<c>Internal</c>).
/// </summary>
public class ServiceOrderNote : TenantEntity
{
    public Guid ServiceOrderId { get; set; }

    /// <summary>Quem escreveu (<c>app_users.id</c>); nulo quando o sistema anotou.</summary>
    public Guid? AuthorId { get; set; }

    /// <summary>Nome de quem escreveu, desnormalizado para a timeline.</summary>
    public string? AuthorName { get; set; }

    public string Body { get; set; } = string.Empty;

    public NoteVisibility Visibility { get; set; } = NoteVisibility.Internal;

    public ServiceOrder? ServiceOrder { get; set; }
}
