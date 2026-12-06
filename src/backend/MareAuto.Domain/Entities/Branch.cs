using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>Filial (DOMINIO §2.1). Sempre existe uma com <see cref="IsDefault"/>=true; multi-filial é P2.</summary>
public class Branch : TenantEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? Street { get; set; }
    public string? Number { get; set; }
    public string? Complement { get; set; }
    public string? District { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string? ZipCode { get; set; }
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
}
