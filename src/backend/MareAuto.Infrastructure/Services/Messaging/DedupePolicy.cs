using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Messaging;

/// <summary>
/// Dedupe, coalescência e teto de marketing (MSG-05; NOTIFICACOES §5). É aqui que se evita o cliente
/// receber a mesma coisa três vezes e a oficina virar spam.
/// </summary>
public sealed class DedupePolicy
{
    private readonly AppDbContext _db;

    public DedupePolicy(AppDbContext db) => _db = db;

    /// <summary>Eventos que SEMPRE saem, mesmo com outra mensagem recente da mesma OS (NOTIFICACOES §5 item 2).</summary>
    public static readonly string[] SemCoalescencia =
        ["quote.sent", "service_order.ready", "payment.received"];

    /// <summary>Eventos que somam no teto semanal de marketing (NOTIFICACOES §5 item 3).</summary>
    public static readonly string[] EventosDeMarketing =
    [
        "radar.matched", "maintenance.due", "warranty.expiring", "customer.birthday",
        // Níveis (NIVEIS.md): "você subiu de nível" e "agora você é Cliente+" são mensagem de
        // RELACIONAMENTO, não aviso de serviço — então contam no teto semanal junto com as outras.
        // Deixar de fora faria o cliente que subiu de degrau e fez aniversário na mesma semana
        // receber quatro mensagens de agrado, que é exatamente o que o teto existe para evitar.
        "customer.tier_up", "customer.vip_granted",
    ];

    /// <summary>Janela do teto de marketing.</summary>
    public static readonly TimeSpan JanelaDeMarketing = TimeSpan.FromDays(7);

    /// <summary>
    /// <c>{tenant}|{eventKey}|{entityType}:{entityId}|{destino}|{canal}</c> (NOTIFICACOES §5 item 1),
    /// cortada em 200 chars (tamanho da coluna).
    /// </summary>
    public static string Chave(Guid tenantId, string eventKey, string? entityType, Guid? entityId, string destino, string canal)
    {
        var entidade = entityType is null && entityId is null ? "-" : $"{entityType}:{entityId}";
        var chave = $"{tenantId}|{eventKey}|{entidade}|{destino}|{canal}";
        return chave.Length <= 200 ? chave : chave[..200];
    }

    /// <summary>
    /// Já saiu (ou está para sair) algo com a mesma chave dentro da janela?
    /// <c>DedupeWindowMinutes == null</c> = janela infinita (1× por entidade);
    /// <c>0</c> = sem dedupe (pode repetir à vontade).
    /// </summary>
    public async Task<bool> JaFoiAsync(Guid tenantId, string dedupeKey, int? janelaMinutos, DateTime agoraUtc, CancellationToken ct)
    {
        if (janelaMinutos == 0) return false;

        var q = _db.OutboxMessages.IgnoreQueryFilters()
            .Where(m => m.TenantId == tenantId
                        && m.DedupeKey == dedupeKey
                        && OutboxMessage.StatusQueContamParaDedupe.Contains(m.Status));

        if (janelaMinutos is int minutos)
        {
            var desde = agoraUtc.AddMinutes(-minutos);
            q = q.Where(m => m.CreatedAt >= desde);
        }

        return await q.AnyAsync(ct);
    }

    /// <summary>
    /// Coalescência por OS: mensagens ao MESMO cliente da MESMA OS em <paramref name="coalesceMinutos"/>
    /// que ainda estão <c>Pending</c> viram <c>Suppressed(Coalesced)</c> — só a última sai. As três
    /// exceções de <see cref="SemCoalescencia"/> nunca engolem nem são engolidas.
    /// </summary>
    public async Task<int> CoalescerAsync(Guid tenantId, string eventKey, string? entityType, Guid? entityId,
        Guid? customerId, int coalesceMinutos, DateTime agoraUtc, CancellationToken ct)
    {
        if (coalesceMinutos <= 0 || customerId is null || entityId is null) return 0;
        if (SemCoalescencia.Contains(eventKey)) return 0;

        var desde = agoraUtc.AddMinutes(-coalesceMinutos);
        var anteriores = await _db.OutboxMessages.IgnoreQueryFilters()
            .Where(m => m.TenantId == tenantId
                        && m.CustomerId == customerId
                        && m.EntityType == entityType
                        && m.EntityId == entityId
                        && m.Channel != OutboxChannel.Email
                        && m.Status == OutboxStatus.Pending
                        && m.CreatedAt >= desde
                        && !SemCoalescencia.Contains(m.EventKey))
            .ToListAsync(ct);

        foreach (var anterior in anteriores)
        {
            anterior.Status = OutboxStatus.Suppressed;
            anterior.SuppressedReason = SuppressedReason.Coalesced;
            anterior.LastError = $"Coalescida com {eventKey}.";
        }
        return anteriores.Count;
    }

    /// <summary>
    /// Quantas mensagens de marketing este cliente já recebeu na semana (as que saíram ou vão sair).
    /// </summary>
    public async Task<int> MarketingNaSemanaAsync(Guid tenantId, Guid customerId, DateTime agoraUtc, CancellationToken ct)
    {
        var desde = agoraUtc - JanelaDeMarketing;
        return await _db.OutboxMessages.IgnoreQueryFilters()
            .CountAsync(m => m.TenantId == tenantId
                             && m.CustomerId == customerId
                             && m.IsMarketing
                             && m.CreatedAt >= desde
                             && (m.Status == OutboxStatus.Pending
                                 || m.Status == OutboxStatus.Sending
                                 || m.Status == OutboxStatus.Sent
                                 || m.Status == OutboxStatus.Retry), ct);
    }

    /// <summary>Teto semanal estourado? (<paramref name="teto"/> = <c>MarketingMaxPerCustomerPerWeek</c>, padrão 3.)</summary>
    public async Task<bool> EstourouMarketingAsync(Guid tenantId, Guid customerId, int teto, DateTime agoraUtc, CancellationToken ct)
    {
        if (teto <= 0) return true;
        return await MarketingNaSemanaAsync(tenantId, customerId, agoraUtc, ct) >= teto;
    }

    /// <summary>
    /// Agregação de grupo (NOTIFICACOES §5 item 4): eventos do mesmo tipo no mesmo JID em 2 min viram
    /// uma mensagem só. Devolve a linha anterior ainda <c>Pending</c> para o despachante concatenar.
    /// </summary>
    public static readonly TimeSpan JanelaDeAgregacaoDeGrupo = TimeSpan.FromMinutes(2);

    public Task<OutboxMessage?> GrupoParaAgregarAsync(Guid tenantId, string eventKey, string destino, DateTime agoraUtc, CancellationToken ct)
    {
        var desde = agoraUtc - JanelaDeAgregacaoDeGrupo;
        return _db.OutboxMessages.IgnoreQueryFilters()
            .Where(m => m.TenantId == tenantId
                        && m.EventKey == eventKey
                        && m.Destination == destino
                        && m.Status == OutboxStatus.Pending
                        && m.CreatedAt >= desde)
            .OrderByDescending(m => m.CreatedAt)
            .FirstOrDefaultAsync(ct);
    }
}
