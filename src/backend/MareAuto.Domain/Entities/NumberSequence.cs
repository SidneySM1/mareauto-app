using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Sequência numérica por tenant (DOMINIO §2.1): <see cref="Key"/> <c>OS</c> ou <c>PO</c>;
/// <see cref="NextValue"/> é o próximo número a entregar.
/// </summary>
public class NumberSequence : TenantEntity
{
    public string Key { get; set; } = string.Empty;
    public int NextValue { get; set; } = 1;
}
