using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Contato adicional do cliente (DOMINIO §2.3; CLI-02) — tipicamente o gestor de frota, o motorista ou
/// o responsável pelo carro numa PJ. <see cref="ReceivesMessages"/> é o que faz o
/// <c>RecipientResolver</c> mandar a mensagem para este número em vez do telefone do cliente.
/// </summary>
public class CustomerContact : TenantEntity
{
    public Guid CustomerId { get; set; }
    public Customer? Customer { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Função/relação ("Gestor de frota", "Esposa", "Motorista").</summary>
    public string? RoleLabel { get; set; }

    /// <summary>E.164 sem <c>+</c>, normalizado por <see cref="Telefone"/>.</summary>
    public string Phone { get; set; } = string.Empty;

    public string? Email { get; set; }

    /// <summary>Recebe as mensagens da oficina no lugar (ou além) do telefone do cliente.</summary>
    public bool ReceivesMessages { get; set; } = true;

    /// <summary>Contato principal da PJ; no máximo um por cliente (garantido pelo endpoint).</summary>
    public bool IsPrimary { get; set; }

    public string? Notes { get; set; }
}
