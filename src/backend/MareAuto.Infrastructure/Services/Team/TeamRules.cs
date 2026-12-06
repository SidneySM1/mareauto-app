using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Team;

/// <summary>
/// Estado do membro na lista de <c>/equipe</c> (TELAS §3.25). Não é enum de domínio (DOMINIO §7):
/// é derivado de <see cref="AppUser"/> (senha + token de convite + <c>IsActive</c>), por isso vive
/// no módulo e não na entidade. Rótulo pt-BR em <c>MareAuto.API.Common.Rotulos.StatusMembro</c>.
/// </summary>
public enum MembroStatus
{
    Ativo,
    Inativo,
    ConvitePendente,
    ConviteVencido,
}

/// <summary>Motivo de uma regra de equipe barrar a ação; <see cref="Nenhuma"/> libera.</summary>
public enum TeamRuleFailure
{
    Nenhuma,

    /// <summary>Gerente mexendo em Owner (criar, promover, rebaixar, desativar) → <c>papel_nao_permitido</c>.</summary>
    PapelNaoPermitido,

    /// <summary>Sobraria a oficina sem nenhum Owner ativo → <c>ultimo_owner</c>.</summary>
    UltimoOwner,

    /// <summary>O ator é o alvo (rebaixar ou desativar a si mesmo) → <c>operacao_invalida</c>.</summary>
    AlvoProprio,

    /// <summary>Reenviar/cancelar convite de quem já entrou → <c>operacao_invalida</c>.</summary>
    ConviteJaAceito,
}

/// <summary>
/// Regras de equipe (REQUISITOS EQP-01/EQP-02; API §2), puras e sem EF, para o endpoint só traduzir
/// em HTTP e os testes exercitarem sem banco. O endpoint passa <c>ownersAtivos</c> já contado.
/// </summary>
public static class TeamRules
{
    /// <summary>Ação gravada no <c>ActivityLog</c> quando o papel muda (auditoria de EQP-01).</summary>
    public const string AcaoPapelAlterado = "equipe.papel_alterado";

    /// <summary>
    /// Conteúdo de <c>ActivityLog.ChangesJson</c> da troca de papel: papel antigo, novo e o aviso de que
    /// vale no próximo acesso (o papel vive no claim <c>role</c> do access token, que dura 8 h).
    /// </summary>
    public static object AuditoriaDeTrocaDePapel(UserRole de, UserRole para) =>
        new { de = de.ToString(), para = para.ToString(), vigencia = "proximo_acesso" };

    /// <summary>Convite ainda não aceito: sem senha e com token gravado.</summary>
    public static bool ConvitePendente(AppUser u) => u.PasswordHash is null && u.InviteTokenHash is not null;

    /// <summary>Convite pendente cujo prazo (7 dias) passou — o aceite devolve <c>410 convite_expirado</c>.</summary>
    public static bool ConviteVencido(AppUser u, DateTime agora) =>
        ConvitePendente(u) && (u.InviteExpiresAt is null || u.InviteExpiresAt < agora);

    /// <summary>Estado mostrado na lista: convite antes de ativo/inativo (quem nunca entrou não é "ativo").</summary>
    public static MembroStatus Status(AppUser u, DateTime agora)
    {
        if (ConvitePendente(u)) return ConviteVencido(u, agora) ? MembroStatus.ConviteVencido : MembroStatus.ConvitePendente;
        return u.IsActive ? MembroStatus.Ativo : MembroStatus.Inativo;
    }

    /// <summary>Convidar/promover: só o Owner cria outro Owner (REQUISITOS §3, "Gerente não cria Owner").</summary>
    public static TeamRuleFailure PodeAtribuirPapel(UserRole ator, UserRole papelAlvo) =>
        papelAlvo == UserRole.Owner && ator != UserRole.Owner
            ? TeamRuleFailure.PapelNaoPermitido
            : TeamRuleFailure.Nenhuma;

    /// <summary>
    /// Trocar o papel de um membro: Gerente não toca em Owner, ninguém se rebaixa e o último Owner
    /// ativo não sai de Owner (senão a oficina perde quem liga/desliga módulos).
    /// </summary>
    public static TeamRuleFailure PodeTrocarPapel(Guid atorId, UserRole atorPapel, AppUser alvo, UserRole novoPapel, int ownersAtivos)
    {
        if (alvo.Role == novoPapel) return TeamRuleFailure.Nenhuma;
        if (alvo.Role == UserRole.Owner && atorPapel != UserRole.Owner) return TeamRuleFailure.PapelNaoPermitido;
        if (PodeAtribuirPapel(atorPapel, novoPapel) is var f && f != TeamRuleFailure.Nenhuma) return f;
        if (alvo.Id == atorId) return TeamRuleFailure.AlvoProprio;
        if (alvo.Role == UserRole.Owner && alvo.IsActive && ownersAtivos <= 1) return TeamRuleFailure.UltimoOwner;
        return TeamRuleFailure.Nenhuma;
    }

    /// <summary>Ativar/desativar: ninguém se desativa; o último Owner ativo não pode ser desativado.</summary>
    public static TeamRuleFailure PodeMudarAtivo(Guid atorId, UserRole atorPapel, AppUser alvo, bool ativo, int ownersAtivos)
    {
        if (alvo.IsActive == ativo) return TeamRuleFailure.Nenhuma;
        if (alvo.Role == UserRole.Owner && atorPapel != UserRole.Owner) return TeamRuleFailure.PapelNaoPermitido;
        if (alvo.Id == atorId) return TeamRuleFailure.AlvoProprio;
        if (!ativo && alvo.Role == UserRole.Owner && alvo.IsActive && ownersAtivos <= 1) return TeamRuleFailure.UltimoOwner;
        return TeamRuleFailure.Nenhuma;
    }

    /// <summary>Reenviar ou cancelar convite só faz sentido enquanto ele estiver pendente.</summary>
    public static TeamRuleFailure PodeMexerNoConvite(AppUser alvo) =>
        ConvitePendente(alvo) ? TeamRuleFailure.Nenhuma : TeamRuleFailure.ConviteJaAceito;
}
