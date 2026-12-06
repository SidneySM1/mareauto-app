using MareAuto.Domain.Entities;

namespace MareAuto.Domain.Events;

/// <summary>
/// Eventos do módulo `clientes` (NOTIFICACOES §3). As chaves são exatamente
/// <c>customer.opted_out</c> e <c>customer.birthday</c> — a seed de `mensagens` tem uma
/// <c>NotificationRule</c> para cada uma com esse nome.
/// </summary>
public sealed record CustomerOptedOutEvent : DomainEvent
{
    public const string Key = "customer.opted_out";

    /// <summary>
    /// Opt-out registrado (link público, palavra SAIR no WhatsApp ou pedido na recepção). Avisa a
    /// Recepção in-app; não manda nada ao cliente — ele acabou de pedir para não receber mensagens.
    /// <paramref name="tipoOptOut"/> alimenta <c>{{resumo.tipoOptOut}}</c> do template.
    /// </summary>
    public CustomerOptedOutEvent(Customer cliente, string tipoOptOut, string origem, Guid? actorId, bool reativo = false)
        : base(Key, cliente.TenantId, nameof(Customer), cliente.Id)
    {
        CustomerId = cliente.Id;
        ActorId = actorId;
        IsReactive = reativo;
        Variables = new Dictionary<string, object?>
        {
            ["cliente.nome"] = cliente.Name,
            ["cliente.primeiroNome"] = cliente.PrimeiroNome,
            ["cliente.telefone"] = cliente.Phone,
            ["resumo.tipoOptOut"] = tipoOptOut,
            ["resumo.origem"] = origem,
        };
    }
}

/// <summary>
/// Aniversário do cliente (marketing, desligado por padrão). O DISPARO é do <c>BirthdayJob</c> do
/// módulo `lembretes`; `clientes` só é dono do contrato — a data vem de
/// <see cref="Customer.BirthDate"/> e o `lembretes` monta este evento com os dados daqui.
/// </summary>
public sealed record CustomerBirthdayEvent : DomainEvent
{
    public const string Key = "customer.birthday";

    public CustomerBirthdayEvent(Customer cliente, string oficina, string linkOptOut)
        : base(Key, cliente.TenantId, nameof(Customer), cliente.Id)
    {
        CustomerId = cliente.Id;
        Variables = new Dictionary<string, object?>
        {
            ["cliente.nome"] = cliente.Name,
            ["cliente.primeiroNome"] = cliente.PrimeiroNome,
            ["oficina.nome"] = oficina,
            ["link.optout"] = linkOptOut,
        };
    }
}
