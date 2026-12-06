using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Messaging;

/// <summary>
/// Quem recebe (NOTIFICACOES §1 e §7 item 2): papéis → usuários ativos; mecânico/agente/fila da OS
/// vindos das chaves reservadas do evento (<see cref="DomainEventKeys"/>); cliente → telefone com
/// consentimento; grupo → JID da regra.
/// <c>FallbackRoles</c> só entra quando NENHUM usuário ativo dos papéis principais existe no tenant
/// (oficina sem estoquista: o pedido de peça cai na Recepção, em vez de sumir).
/// </summary>
public sealed class RecipientResolver
{
    private readonly AppDbContext _db;
    private readonly IMessagingLookup _lookup;

    public RecipientResolver(AppDbContext db, IMessagingLookup lookup)
    {
        _db = db;
        _lookup = lookup;
    }

    /// <summary>Usuário da equipe resolvido: id, nome, papel e telefone (quando aceita WhatsApp).</summary>
    public sealed record Membro(Guid Id, string Nome, UserRole Papel, string? Telefone, bool AceitaWhatsApp);

    /// <summary>
    /// Usuários ativos dos papéis da regra + os usuários citados no evento (mecânico, agente),
    /// aplicando <c>FallbackRoles</c> quando preciso. Sem duplicados.
    /// </summary>
    public async Task<IReadOnlyList<Membro>> EquipeAsync(Guid tenantId, NotificationRule regra, IDomainEvent evento, CancellationToken ct)
    {
        var papeis = regra.Papeis.ToList();
        var papeisDoEvento = PapeisDoEvento(evento);
        foreach (var p in papeisDoEvento)
            if (!papeis.Contains(p)) papeis.Add(p);

        var membros = papeis.Count == 0 ? [] : await PorPapeisAsync(tenantId, papeis, ct);

        // Fallback: ninguém ativo nos papéis principais da REGRA (os do evento são extra, não contam).
        if (membros.Count == 0 && regra.PapeisFallback.Count > 0)
            membros = await PorPapeisAsync(tenantId, regra.PapeisFallback, ct);

        var extras = UsuariosDoEvento(evento);
        if (extras.Count > 0)
        {
            var jaTem = membros.Select(m => m.Id).ToHashSet();
            var faltando = extras.Where(id => !jaTem.Contains(id)).ToList();
            if (faltando.Count > 0)
                membros = [.. membros, .. await PorIdsAsync(tenantId, faltando, ct)];
        }

        return membros;
    }

    private async Task<List<Membro>> PorPapeisAsync(Guid tenantId, IReadOnlyList<UserRole> papeis, CancellationToken ct)
    {
        var nomes = papeis.ToList();
        return await _db.AppUsers.IgnoreQueryFilters()
            .Where(u => u.TenantId == tenantId && u.IsActive && u.PasswordHash != null && nomes.Contains(u.Role))
            .OrderBy(u => u.Name)
            .Select(u => new Membro(u.Id, u.Name, u.Role, u.Phone, u.NotifyByWhatsApp))
            .ToListAsync(ct);
    }

    private async Task<List<Membro>> PorIdsAsync(Guid tenantId, IReadOnlyList<Guid> ids, CancellationToken ct) =>
        await _db.AppUsers.IgnoreQueryFilters()
            .Where(u => u.TenantId == tenantId && u.IsActive && ids.Contains(u.Id))
            .Select(u => new Membro(u.Id, u.Name, u.Role, u.Phone, u.NotifyByWhatsApp))
            .ToListAsync(ct);

    /// <summary>
    /// Cliente do evento com telefone e consentimento. <c>null</c> quando o evento não fala com cliente
    /// ou o módulo <c>clientes</c> ainda não está integrado.
    /// </summary>
    public async Task<ClienteMensagens?> ClienteAsync(Guid tenantId, IDomainEvent evento, CancellationToken ct)
    {
        if (evento.CustomerId is not Guid customerId) return null;

        var cliente = await _lookup.ClienteAsync(tenantId, customerId, ct);
        var telefoneDoEvento = Texto(evento, DomainEventKeys.TelefoneCliente);

        if (cliente is null)
        {
            // Sem o módulo clientes: dá para enviar se quem publicou o evento já trouxe o telefone.
            if (string.IsNullOrWhiteSpace(telefoneDoEvento)) return null;
            var nome = Texto(evento, "cliente.nome") ?? Texto(evento, "cliente.primeiroNome") ?? "Cliente";
            return new ClienteMensagens(customerId, nome, telefoneDoEvento, true, true, false);
        }

        // Contato PJ com ReceivesMessages: o evento manda o telefone certo.
        return string.IsNullOrWhiteSpace(telefoneDoEvento) ? cliente : cliente with { Telefone = telefoneDoEvento };
    }

    /// <summary>JID do grupo: o do evento, senão o da regra. Vazio = evento de grupo não sai.</summary>
    public static string? GrupoJid(NotificationRule regra, IDomainEvent evento) =>
        Texto(evento, DomainEventKeys.GrupoJid) ?? (string.IsNullOrWhiteSpace(regra.GroupJid) ? null : regra.GroupJid);

    /// <summary>Preferência do usuário por evento (P2): sem linha, vale a regra do tenant.</summary>
    public Task<UserNotificationPreference?> PreferenciaAsync(Guid tenantId, Guid userId, string eventKey, CancellationToken ct) =>
        _db.UserNotificationPreferences.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.UserId == userId && p.EventKey == eventKey, ct);

    // ───────────────────────── chaves reservadas do evento ─────────────────────────

    public static IReadOnlyList<Guid> UsuariosDoEvento(IDomainEvent evento)
    {
        if (!evento.Variables.TryGetValue(DomainEventKeys.DestinatariosUsuarios, out var valor) || valor is null) return [];
        return valor switch
        {
            Guid g => [g],
            IEnumerable<Guid> muitos => muitos.Distinct().ToList(),
            IEnumerable<object?> mistos => mistos.Select(Converter).OfType<Guid>().Distinct().ToList(),
            string s => Guid.TryParse(s, out var g2) ? [g2] : [],
            _ => [],
        };

        static Guid? Converter(object? o) => o switch
        {
            Guid g => g,
            string s when Guid.TryParse(s, out var g) => g,
            _ => null,
        };
    }

    public static IReadOnlyList<UserRole> PapeisDoEvento(IDomainEvent evento)
    {
        if (!evento.Variables.TryGetValue(DomainEventKeys.DestinatariosPapeis, out var valor) || valor is null) return [];
        var brutos = valor switch
        {
            UserRole p => [p.ToString()],
            string s => new List<string> { s },
            IEnumerable<string> muitos => muitos.ToList(),
            IEnumerable<UserRole> papeis => papeis.Select(p => p.ToString()).ToList(),
            IEnumerable<object?> mistos => mistos.Select(o => o?.ToString() ?? string.Empty).ToList(),
            _ => [],
        };

        var saida = new List<UserRole>();
        foreach (var b in brutos)
            if (UserRoles.TryParse(b, out var papel) && !saida.Contains(papel))
                saida.Add(papel);
        return saida;
    }

    public static string? Texto(IDomainEvent evento, string chave) =>
        evento.Variables.TryGetValue(chave, out var valor) && valor is not null
            ? valor as string ?? valor.ToString()
            : null;
}
