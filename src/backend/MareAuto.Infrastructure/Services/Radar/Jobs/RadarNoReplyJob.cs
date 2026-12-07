using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Radar.Jobs;

/// <summary>
/// <c>radar.no_reply</c> (NOTIFICACOES §3; RAD-06): passaram <c>RadarContactNoReplyHours</c> (72)
/// desde o Match e o cliente não respondeu nem ninguém registrou tentativa de contato. Vira aviso
/// in-app para a FILA da OS — "ligar?" —, não outra mensagem ao cliente.
///
/// Mandar um segundo WhatsApp a quem não respondeu ao primeiro é o caminho curto para o bloqueio do
/// número; o que resolve é um telefonema de alguém da recepção, e para isso basta o sino.
///
/// O dedupe de 1×/OS é do despachante (<c>DedupeWindowMinutes = null</c> no catálogo), então o job
/// pode ser idempotente de graça: reexecutar não gera aviso repetido.
/// </summary>
public sealed class RadarNoReplyJob : IScheduledJob
{
    /// <summary>Teto por execução: é um aviso de acompanhamento, não uma fila de processamento.</summary>
    public const int MaximoPorExecucao = 30;

    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly ILogger<RadarNoReplyJob> _log;
    private readonly TimeProvider _relogio;

    public RadarNoReplyJob(AppDbContext db, IUnitOfWork uow, ILogger<RadarNoReplyJob> log, TimeProvider? relogio = null)
    {
        _db = db;
        _uow = uow;
        _log = log;
        _relogio = relogio ?? TimeProvider.System;
    }

    public string Key => "radar.no_reply";

    public TimeSpan Interval => TimeSpan.FromHours(1);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        var settings = await _db.TenantSettings.AsNoTracking().FirstOrDefaultAsync(ct);
        if (settings is null || !settings.RadarEnabled) return;

        var horas = Math.Max(settings.RadarContactNoReplyHours, 1);
        var limite = _relogio.GetUtcNow().UtcDateTime.AddHours(-horas);

        var candidatas =
            from s in _db.RadarSuggestions.AsNoTracking()
            join os in _db.ServiceOrders.AsNoTracking() on s.ServiceOrderId equals os.Id
            where s.Status == RadarSuggestionStatus.Matched
                  && s.DecidedAt != null && s.DecidedAt <= limite
                  && s.OutboxMessageId != null                       // só houve espera se houve mensagem
                  && os.Status == ServiceOrderStatus.Contact          // ainda não evoluiu
                  && os.CustomerRepliedAt == null
                  && !_db.ContactAttempts.Any(t => t.ServiceOrderId == os.Id)
            orderby s.DecidedAt
            select new
            {
                os.Id,
                os.Number,
                os.CustomerId,
                os.VehicleId,
                os.QueueRole,
                os.AssignedAgentId,
            };

        var pendentes = await candidatas.Take(MaximoPorExecucao).ToListAsync(ct);
        if (pendentes.Count == 0) return;

        var clienteIds = pendentes.Select(p => p.CustomerId).Distinct().ToList();
        var clientes = await _db.Customers.AsNoTracking()
            .Where(c => clienteIds.Contains(c.Id))
            .Select(c => new { c.Id, c.Name })
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        var veiculoIds = pendentes.Select(p => p.VehicleId).Distinct().ToList();
        var veiculos = await _db.Vehicles.AsNoTracking()
            .Where(v => veiculoIds.Contains(v.Id))
            .ToDictionaryAsync(v => v.Id, ct);

        foreach (var os in pendentes)
        {
            ct.ThrowIfCancellationRequested();

            var veiculo = veiculos.GetValueOrDefault(os.VehicleId) ?? new Vehicle();
            _db.AddEvent(new RadarNoReplyEvent(
                tenantId, os.Id, os.Number, os.CustomerId,
                RadarFormato.PrimeiroNome(clientes.GetValueOrDefault(os.CustomerId)),
                RadarFallbackTexts.Veiculo(veiculo),
                os.QueueRole, os.AssignedAgentId, horas));
        }

        await _uow.CommitAsync(ct);

        _log.LogInformation("Radar: {Qtd} atendimento(s) sem resposta há {Horas} h no tenant {TenantId}.",
            pendentes.Count, horas, tenantId);
    }
}
