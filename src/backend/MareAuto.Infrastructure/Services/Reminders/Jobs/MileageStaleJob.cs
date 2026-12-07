using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Reminders.Jobs;

/// <summary>
/// "Km não atualizado há 6 meses" (LEM-01) — a ÚNICA tarefa deste módulo que NÃO fala com o cliente.
///
/// Não existe chave de evento para isto em NOTIFICACOES §3, e isso não é esquecimento: perguntar a
/// quilometragem por WhatsApp sem motivo é a mensagem que faz o cliente bloquear a oficina. O
/// lembrete nasce <see cref="ReminderChannel.InApp"/>, aparece na fila de <c>/lembretes</c> e a
/// recepção resolve quando o carro aparecer — ou aproveita um contato que já ia acontecer.
///
/// Por que importa: sem km recente o plano preventivo e o Radar trabalham com PROJEÇÃO
/// (<c>DefaultDailyKm</c>), e projeção errada vira sugestão errada. Esta é a tarefa que mantém a
/// base honesta.
/// </summary>
public sealed class MileageStaleJob : IScheduledJob
{
    /// <summary>Quanto tempo sem leitura de odômetro conta como "parado" (LEM-01: 6 meses).</summary>
    public static readonly TimeSpan Tolerancia = TimeSpan.FromDays(180);

    /// <summary>Teto do lote diário: é fila de trabalho humano, não relatório.</summary>
    public const int MaximoPorDia = 20;

    /// <summary>Teto de veículos lidos na varredura.</summary>
    private const int TetoDeVarredura = 2000;

    private readonly AppDbContext _db;
    private readonly IReminderService _lembretes;
    private readonly IUnitOfWork _uow;
    private readonly ILogger<MileageStaleJob> _log;
    private readonly TimeProvider _relogio;

    public MileageStaleJob(AppDbContext db, IReminderService lembretes, IUnitOfWork uow,
        ILogger<MileageStaleJob> log, TimeProvider? relogio = null)
    {
        _db = db;
        _lembretes = lembretes;
        _uow = uow;
        _log = log;
        _relogio = relogio ?? TimeProvider.System;
    }

    public string Key => "reminders.mileage_stale";

    /// <summary>30 min: é lote diário, e fora da janela do lote o job nem consulta.</summary>
    public TimeSpan Interval => TimeSpan.FromMinutes(30);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        var agoraUtc = _relogio.GetUtcNow().UtcDateTime;
        if (!HorariosDeLembrete.NaJanelaDoLote(localNow, HorariosDeLembrete.HorarioDoLote)) return;

        var inicioDoDia = HorariosDeLembrete.InicioDoDiaUtc(localNow, agoraUtc);
        if (await _lembretes.LoteDoDiaJaRodouAsync(tenantId, ReminderType.MileageUpdate, inicioDoDia, ct)) return;

        var limite = agoraUtc - Tolerancia;
        var hoje = HorariosDeLembrete.DiaLocal(localNow);

        // Veículo ativo cujo odômetro nunca foi lido ou foi lido há mais de 6 meses. `MileageUpdatedAt`
        // é mantido pelo módulo veiculos (MileageService); aqui só se lê.
        var veiculos = await _db.Vehicles.AsNoTracking()
            .Where(v => v.TenantId == tenantId
                        && v.Status == VehicleStatus.Active
                        && (v.MileageUpdatedAt == null || v.MileageUpdatedAt < limite))
            .OrderBy(v => v.MileageUpdatedAt)
            .Take(TetoDeVarredura)
            .ToListAsync(ct);
        if (veiculos.Count == 0) return;

        // Cliente ativo: tarefa interna não exige consentimento (nada vai ao WhatsApp), mas não faz
        // sentido abrir tarefa para cliente desativado.
        var clienteIds = veiculos.Select(v => v.CustomerId).Distinct().ToList();
        var ativos = (await _db.Customers.AsNoTracking()
            .Where(c => c.TenantId == tenantId && clienteIds.Contains(c.Id) && c.IsActive)
            .Select(c => c.Id)
            .ToListAsync(ct)).ToHashSet();

        // Recorrência de 6 meses por veículo, numa consulta só (LEM-01). Aqui o pré-filtro em lote
        // importa de verdade: a varredura pode trazer milhares de carros e quase todos já estarem na
        // fila, e uma consulta por item viraria milhares de idas ao banco para criar vinte tarefas.
        var jaNaFila = await _lembretes.EscoposNaJanelaAsync(tenantId, ReminderType.MileageUpdate,
            ReminderService.JanelaDoOdometro, agoraUtc, ct);

        var criados = new List<Guid>();
        foreach (var veiculo in veiculos)
        {
            ct.ThrowIfCancellationRequested();
            if (criados.Count >= MaximoPorDia) break;
            if (!ativos.Contains(veiculo.CustomerId)) continue;
            if (jaNaFila.Contains(veiculo.Id)) continue;

            var meses = veiculo.MileageUpdatedAt is { } quando
                ? Math.Max((int)((agoraUtc - quando).TotalDays / 30), 1)
                : 0;

            var lembrete = await _lembretes.GarantirAsync(new NovoLembrete(
                TenantId: tenantId,
                Tipo: ReminderType.MileageUpdate,
                CustomerId: veiculo.CustomerId,
                DueAtUtc: HorariosDeLembrete.ParaUtc(hoje, HorariosDeLembrete.HorarioDoLote, localNow, agoraUtc),
                DedupeKey: ChavesDeLembrete.Odometro(veiculo.Id, hoje),
                // Só tarefa interna: nenhum evento, nenhuma mensagem (ver o comentário da classe).
                Canal: ReminderChannel.InApp,
                Mensagem: TextosDeLembrete.MotivoDoOdometro(TextosDeLembrete.Veiculo(veiculo), meses, veiculo.CurrentMileage),
                Evento: null,
                VehicleId: veiculo.Id), ct);

            if (lembrete is not null) criados.Add(lembrete.Id);
        }

        if (criados.Count == 0) return;

        await _uow.CommitAsync(ct);

        _log.LogInformation("Odômetro parado: {Qtd} tarefa(s) criada(s) no tenant {TenantId}.", criados.Count, tenantId);
    }
}
