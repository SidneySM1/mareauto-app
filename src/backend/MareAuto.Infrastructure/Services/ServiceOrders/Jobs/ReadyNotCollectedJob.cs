using System.Globalization;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.ServiceOrders.Jobs;

/// <summary>
/// RN-31 / OS-12 — carro pronto e não retirado. A escada é: 24 h depois de <c>ReadyAt</c> o aviso vai
/// para a Recepção (in-app); a partir de <c>ReadyNotCollectedWhatsAppHours</c> (48 h por padrão) o
/// cliente também recebe, e depois a cada 3 dias, no MÁXIMO 3 mensagens — passar disso é cobrança,
/// não lembrete.
///
/// O teto de 3 é contado nas <c>OutboxMessage</c> já criadas para a OS com esta chave de evento, por
/// isso reiniciar o processo não zera a contagem. O canal e a janela são do catálogo
/// (NOTIFICACOES §3, dedupe 4320 min = 3 dias); aqui mora só a decisão de QUANDO disparar.
/// </summary>
public sealed class ReadyNotCollectedJob : IScheduledJob
{
    /// <summary>Primeiro aviso (in-app para a Recepção) em 24 h.</summary>
    public const int PrimeiroAvisoHoras = 24;

    /// <summary>Intervalo entre as mensagens seguintes.</summary>
    public const int IntervaloDias = 3;

    /// <summary>Teto de mensagens por OS.</summary>
    public const int MaximoDeMensagens = 3;

    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IServiceOrderService _os;
    private readonly ILogger<ReadyNotCollectedJob> _log;

    public ReadyNotCollectedJob(AppDbContext db, IUnitOfWork uow, IServiceOrderService os, ILogger<ReadyNotCollectedJob> log)
    {
        _db = db;
        _uow = uow;
        _os = os;
        _log = log;
    }

    public string Key => "os.ready_not_collected";

    public TimeSpan Interval => TimeSpan.FromHours(1);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        var settings = await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct) ?? new TenantSettings { TenantId = tenantId };

        var agora = DateTime.UtcNow;
        var limite = agora.AddHours(-PrimeiroAvisoHoras);

        var prontas = await _db.ServiceOrders
            .Where(o => o.TenantId == tenantId && o.Status == ServiceOrderStatus.Ready
                        && o.ReadyAt != null && o.ReadyAt < limite)
            .OrderBy(o => o.ReadyAt)
            .Take(100)
            .ToListAsync(ct);

        if (prontas.Count == 0) return;

        var ids = prontas.Select(o => o.Id).ToList();
        var enviadas = await _db.OutboxMessages.AsNoTracking()
            .Where(m => m.TenantId == tenantId && m.EventKey == OsEventKeys.ReadyNotCollected
                        && m.EntityId != null && ids.Contains(m.EntityId.Value)
                        && m.Status != OutboxStatus.Cancelled)
            .GroupBy(m => m.EntityId!.Value)
            .Select(g => new { OsId = g.Key, Qtd = g.Count(), Ultima = g.Max(m => m.CreatedAt) })
            .ToListAsync(ct);

        var disparados = 0;
        foreach (var os in prontas)
        {
            var historico = enviadas.FirstOrDefault(e => e.OsId == os.Id);
            var quantidade = historico?.Qtd ?? 0;
            if (quantidade >= MaximoDeMensagens) continue;

            // O primeiro sai às 24 h (in-app); a mensagem ao cliente só a partir das 48 h, e os
            // seguintes a cada 3 dias contados do último envio.
            var proximoPermitido = quantidade == 0
                ? os.ReadyAt!.Value.AddHours(PrimeiroAvisoHoras)
                : (historico!.Ultima).AddDays(IntervaloDias);

            if (quantidade == 1)
                proximoPermitido = MaisTarde(proximoPermitido, os.ReadyAt!.Value.AddHours(settings.ReadyNotCollectedWhatsAppHours));

            if (agora < proximoPermitido) continue;

            var contexto = await _os.ContextoAsync(tenantId, os.Id, ct);
            if (contexto is null) continue;

            var prontoEm = os.ReadyAt!.Value.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("pt-BR"));
            _db.AddEvent(new ServiceOrderReadyNotCollectedEvent(contexto, prontoEm));
            disparados++;
        }

        if (disparados == 0) return;

        await _uow.CommitAsync(ct);
        _log.LogInformation("Pronto não retirado: {Qtd} aviso(s) no tenant {TenantId}.", disparados, tenantId);
    }

    private static DateTime MaisTarde(DateTime a, DateTime b) => a > b ? a : b;
}
