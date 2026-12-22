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

    /// <summary>
    /// Dono ou Gerente que TAMBÉM põe a mão no carro — e por isso pode ser o responsável por uma
    /// OS, aparecer na agenda e entrar nas métricas por mecânico.
    ///
    /// <para>
    /// <b>Por que existe.</b> O papel dizia duas coisas ao mesmo tempo: <i>o quanto a pessoa
    /// pode</i> e <i>se ela faz o serviço</i>. Numa oficina de três sócios que são os três
    /// mecânicos — o caso do Rubens, do Levi e do Neto — não havia escolha certa: como Dono eles
    /// sumiam da lista de responsável; como Mecânico passavam a ver só as próprias OS e perdiam
    /// cancelar, reabrir, relatório gerencial, equipe e configurações.
    /// </para>
    ///
    /// <para>
    /// <b>O que ele NÃO muda: permissão.</b> Nenhuma. Quem tem o marcador continua com exatamente
    /// o que o papel dá — isto é visibilidade e atribuição, não poder. E ele não vale para os
    /// outros papéis: Recepção e Comercial não atendem no pátio, e marcar isso neles só
    /// confundiria a agenda.
    /// </para>
    ///
    /// <para>
    /// <b>O cliente nunca vê isto</b> — nem este campo, nem o papel. Ver
    /// <c>CargoVisivelAoClienteTests</c>.
    /// </para>
    /// </summary>
    public bool AtendeNoPatio { get; set; }

    /// <summary>
    /// Salário ou pró-labore mensal (FIN-05). Opcional por pessoa.
    ///
    /// <para>
    /// Preenchido, a ficha oferece "Gerar conta fixa do salário", que cria uma
    /// <c>PayableSchedule</c> mensal com ESTE valor. O sistema <b>repete o que foi definido; não
    /// calcula folha</b> — hora extra, falta e encargo dependem do ponto e do contador, e um
    /// salário calculado errado é pior que nenhum, porque alguém paga o chute.
    /// </para>
    ///
    /// <para>
    /// DADO SENSÍVEL: só sai em DTO para quem tem <c>financeiro.ver</c> (Dono, Gerente,
    /// Financeiro), e toda alteração vai para <c>activity_logs</c> como qualquer mudança de valor.
    /// </para>
    /// </summary>
    public decimal? SalarioMensal { get; set; }

    /// <summary>Dia do mês em que o salário é pago (1–31). Vira o dia da conta fixa.</summary>
    public int? DiaDoPagamento { get; set; }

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
