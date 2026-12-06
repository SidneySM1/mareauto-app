namespace MareAuto.Domain.Events;

/// <summary>
/// Evento de domínio publicado na MESMA transação da mutação (NOTIFICACOES §7): o endpoint
/// chama <c>AppDbContext.AddEvent</c> e o <c>IUnitOfWork.CommitAsync</c> despacha no
/// <c>INotificationDispatcher</c> antes do SaveChanges final. Chaves <c>entidade.acao</c> em inglês.
/// </summary>
public interface IDomainEvent
{
    /// <summary>Ex.: <c>service_order.ready</c>, <c>team.invited</c>.</summary>
    string EventKey { get; }
    Guid TenantId { get; }
    /// <summary>Nome da entidade de origem (ex.: <c>ServiceOrder</c>).</summary>
    string EntityType { get; }
    Guid EntityId { get; }
    /// <summary>Cliente destinatário, quando o evento fala com ele.</summary>
    Guid? CustomerId { get; }
    /// <summary>Quem causou o evento (usuário); nulo para sistema/worker.</summary>
    Guid? ActorId { get; }
    /// <summary>Variáveis para os templates (<c>{{cliente.nome}}</c> → chave <c>cliente.nome</c>).</summary>
    IReadOnlyDictionary<string, object?> Variables { get; }
    /// <summary>Resposta a uma ação do cliente: pode usar a janela reativa (até 22h).</summary>
    bool IsReactive { get; }
}

/// <summary>
/// Base conveniente para os <c>record</c>s de evento de cada módulo
/// (<c>Domain/Events/&lt;Modulo&gt;Events.cs</c>). <see cref="Variables"/> é o "payload" do evento.
/// </summary>
public abstract record DomainEvent : IDomainEvent
{
    protected DomainEvent(string eventKey, Guid tenantId, string entityType, Guid entityId)
    {
        EventKey = eventKey;
        TenantId = tenantId;
        EntityType = entityType;
        EntityId = entityId;
    }

    public string EventKey { get; }
    public Guid TenantId { get; }
    public string EntityType { get; }
    public Guid EntityId { get; }
    public Guid? CustomerId { get; init; }
    public Guid? ActorId { get; init; }
    public IReadOnlyDictionary<string, object?> Variables { get; init; } = SemVariaveis;
    public bool IsReactive { get; init; }
    public DateTime OccurredAt { get; init; } = DateTime.UtcNow;

    public static readonly IReadOnlyDictionary<string, object?> SemVariaveis =
        new Dictionary<string, object?>();
}

/// <summary>Evento genérico para quem não precisa de um record próprio.</summary>
public sealed record GenericDomainEvent : DomainEvent
{
    public GenericDomainEvent(string eventKey, Guid tenantId, string entityType, Guid entityId,
        IReadOnlyDictionary<string, object?>? variables = null)
        : base(eventKey, tenantId, entityType, entityId)
    {
        if (variables is not null) Variables = variables;
    }
}
