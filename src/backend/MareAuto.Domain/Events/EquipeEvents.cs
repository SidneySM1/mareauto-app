namespace MareAuto.Domain.Events;

/// <summary>
/// Eventos do módulo <c>equipe</c> (PLANO §3.2; NOTIFICACOES §3).
///
/// O módulo NÃO declara record novo: os dois eventos que ele dispara já têm dono.
/// <list type="bullet">
///   <item><c>team.invited</c> — record <see cref="TeamInvitedEvent"/>, da fundação
///   (<c>FundacaoEvents.cs</c>), usado por <c>POST /api/admin/tenants</c> e reaproveitado pelo convite
///   de equipe (<c>POST /api/equipe/convites</c> e o reenvio). Mesma chave, mesmas variáveis
///   (<c>usuario.nome</c>, <c>usuario.papel</c>, <c>link.convite</c>, <c>convite.expiraEm</c>,
///   <c>oficina.nome</c>), então um template só atende os dois caminhos.</item>
///   <item><c>service_order.assigned</c> — record do módulo <c>os</c>; disparado pela reatribuição em
///   lote (EQP-04, P1), cuja execução pertence a <c>execucao</c>/<c>os</c> porque mexe em
///   <c>ServiceOrder</c>. A equipe só oferece a tela (<c>features/equipe/reassign-modal</c>).</item>
/// </list>
/// Este arquivo existe para as chaves não virarem string solta no endpoint e para registrar, em código,
/// de quem é cada record — duplicar o record quebraria a regra "um dono por evento".
/// </summary>
public static class EquipeEventKeys
{
    /// <summary>Convite de equipe (EM + WT com link, 7 dias). Record: <see cref="TeamInvitedEvent"/> (fundação).</summary>
    public const string Invited = TeamInvitedEvent.Key;

    /// <summary>Recuperação de senha. Record: <see cref="TeamPasswordResetEvent"/> (fundação).</summary>
    public const string PasswordReset = TeamPasswordResetEvent.Key;

    /// <summary>Atribuição/troca de mecânico, inclusive a reatribuição em lote. Record: módulo <c>os</c>.</summary>
    public const string ServiceOrderAssigned = "service_order.assigned";
}
