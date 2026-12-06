namespace MareAuto.Domain.Events;

/// <summary>
/// Eventos da fundação (PLANO §3.1): convite de equipe e recuperação de senha.
/// Variáveis seguem NOTIFICACOES §2 (<c>usuario.*</c>, <c>link.*</c>, <c>oficina.*</c>).
/// </summary>
public sealed record TeamInvitedEvent : DomainEvent
{
    public const string Key = "team.invited";

    public TeamInvitedEvent(Guid tenantId, Guid userId, string nome, string email, string papel,
        string conviteUrl, DateTime expiraEm, string oficina, Guid? actorId)
        : base(Key, tenantId, "AppUser", userId)
    {
        ActorId = actorId;
        Variables = new Dictionary<string, object?>
        {
            ["usuario.nome"] = nome,
            ["usuario.email"] = email,
            ["usuario.papel"] = papel,
            ["link.convite"] = conviteUrl,
            ["convite.expiraEm"] = expiraEm,
            ["oficina.nome"] = oficina,
        };
    }
}

public sealed record TeamPasswordResetEvent : DomainEvent
{
    public const string Key = "team.password_reset";

    public TeamPasswordResetEvent(Guid tenantId, Guid userId, string nome, string email,
        string linkRedefinir, DateTime expiraEm, string oficina)
        : base(Key, tenantId, "AppUser", userId)
    {
        Variables = new Dictionary<string, object?>
        {
            ["usuario.nome"] = nome,
            ["usuario.email"] = email,
            ["link.redefinir"] = linkRedefinir,
            ["link.expiraEm"] = expiraEm,
            ["oficina.nome"] = oficina,
        };
    }
}
