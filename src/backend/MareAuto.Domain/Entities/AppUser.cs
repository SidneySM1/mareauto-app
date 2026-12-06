using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>Membro da equipe (DOMINIO §2.1). E-mail único por tenant; login por e-mail + senha.</summary>
public class AppUser : TenantEntity
{
    public string Name { get; set; } = string.Empty;
    /// <summary>Gravado em minúsculas.</summary>
    public string Email { get; set; } = string.Empty;
    /// <summary>Nulo enquanto o convite estiver pendente.</summary>
    public string? PasswordHash { get; set; }
    public UserRole Role { get; set; } = UserRole.Receptionist;
    /// <summary>WhatsApp da equipe, E.164 sem <c>+</c>.</summary>
    public string? Phone { get; set; }
    public string? AvatarUrl { get; set; }
    /// <summary>Ex.: <c>["Freios","Elétrica"]</c>.</summary>
    public string[]? Specialties { get; set; }
    public decimal? DefaultCommissionPercent { get; set; }
    /// <summary><c>#RRGGBB</c>.</summary>
    public string? CalendarColor { get; set; }
    public Guid? BranchId { get; set; }
    public bool IsActive { get; set; } = true;
    public bool NotifyByWhatsApp { get; set; } = true;
    /// <summary>SHA-256 hex do token de convite (7 dias).</summary>
    public string? InviteTokenHash { get; set; }
    public DateTime? InviteExpiresAt { get; set; }
    /// <summary>SHA-256 hex do token de recuperação (1 h).</summary>
    public string? PasswordResetTokenHash { get; set; }
    public DateTime? PasswordResetExpiresAt { get; set; }
    public DateTime? LastLoginAt { get; set; }
    /// <summary>jsonb: <c>{ "tema": "light|dark|system", "densidade": "confortavel|compacta" }</c>.</summary>
    public string? PreferencesJson { get; set; }

    public Branch? Branch { get; set; }
    public ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();

    /// <summary>Convite ainda não aceito (sem senha e com token vigente).</summary>
    public bool ConvitePendente => PasswordHash is null && InviteTokenHash is not null;
}
