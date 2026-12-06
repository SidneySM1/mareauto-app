using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Refresh token opaco (DOMINIO §2.1): 30 dias, rotativo, guardado só como SHA-256 hex
/// (<see cref="TokenHash"/> único no sistema inteiro). <see cref="ReplacedByTokenHash"/> liga a cadeia de rotação.
/// </summary>
public class RefreshToken : TenantEntity
{
    public Guid UserId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? CreatedByIp { get; set; }
    public string? ReplacedByTokenHash { get; set; }

    public AppUser? User { get; set; }

    public bool Ativo => RevokedAt is null && ExpiresAt > DateTime.UtcNow;
}
