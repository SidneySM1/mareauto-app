using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Reminders.Jobs;

/// <summary>
/// <c>maintenance.due</c> (LEM-01; NOTIFICACOES §3 e §7): o lote diário de lembretes de manutenção
/// preventiva. Executado pelo <c>SchedulerWorker</c> da fundação, por tenant, com o
/// <c>CurrentTenant</c> já recortado e <c>localNow</c> no fuso da oficina.
///
/// ESTE JOB NÃO CALCULA NADA DE MANUTENÇÃO. Quem decide se um item está <c>DueSoon</c> ou
/// <c>Overdue</c> é o <c>MaintenancePlanCalculator</c> do módulo <c>manutencao</c> (e o worker dele,
/// às 02:00). Aqui só se LÊ o plano, escolhe-se a quem avisar e publica-se o evento — nem intervalo,
/// nem projeção de km são refeitos, e o km usado é o gravado no veículo.
///
/// Três decisões que valem explicação:
/// <list type="number">
///   <item><b>um aviso por VEÍCULO, não por item.</b> O catálogo pede dedupe "43200/veículo"
///   (30 dias). Um carro com óleo, filtro e correia vencidos renderia três mensagens quase iguais no
///   mesmo minuto; sai só a mais urgente (vencida antes de "vence em breve").</item>
///   <item><b>exige opt-in de marketing.</b> A preventiva é marketing por RN-33/NOTIFICACOES §0:
///   sem consentimento não há nada a fazer com o lembrete, então ele não nasce — em vez de encher a
///   fila da recepção com linhas que nunca viram mensagem.</item>
///   <item><b>lote pequeno e uma vez por dia</b> (NOTIFICACOES §0 item 4): a janela de disparo é de
///   1 h e o teto é <see cref="MaximoPorDia"/>. A guarda de "já rodou hoje" está no BANCO, não em
///   memória — um deploy às 9h05 não pode valer um segundo lote.</item>
/// </list>
/// </summary>
public sealed class MaintenanceDueJob : IScheduledJob
{
    /// <summary>Teto do lote diário por oficina (NOTIFICACOES §0 item 4: "lote pequeno diário").</summary>
    public const int MaximoPorDia = 30;

    /// <summary>Teto de planos lidos numa varredura (a ordenação por urgência é feita em memória).</summary>
    private const int TetoDeVarredura = 2000;

    private readonly AppDbContext _db;
    private readonly IReminderService _lembretes;
    private readonly IUnitOfWork _uow;
    private readonly ILogger<MaintenanceDueJob> _log;
    private readonly TimeProvider _relogio;

    public MaintenanceDueJob(AppDbContext db, IReminderService lembretes, IUnitOfWork uow,
        ILogger<MaintenanceDueJob> log, TimeProvider? relogio = null)
    {
        _db = db;
        _lembretes = lembretes;
        _uow = uow;
        _log = log;
        _relogio = relogio ?? TimeProvider.System;
    }

    public string Key => "reminders.maintenance_due";

    /// <summary>10 min: a janela de 1 h do lote nunca escapa e o custo fora dela é zero.</summary>
    public TimeSpan Interval => TimeSpan.FromMinutes(10);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        var agoraUtc = _relogio.GetUtcNow().UtcDateTime;
        if (!HorariosDeLembrete.NaJanelaDoLote(localNow, HorariosDeLembrete.HorarioDoLote)) return;

        var inicioDoDia = HorariosDeLembrete.InicioDoDiaUtc(localNow, agoraUtc);
        if (await _lembretes.LoteDoDiaJaRodouAsync(tenantId, ReminderType.MaintenanceDue, inicioDoDia, ct)) return;

        var settings = await _db.TenantSettings.AsNoTracking()
            .Where(s => s.TenantId == tenantId)
            .Select(s => new { s.MaintenanceReminderDaysBefore, s.MaintenanceDueSoonKm })
            .FirstOrDefaultAsync(ct);
        if (settings is null) return;

        var hoje = HorariosDeLembrete.DiaLocal(localNow);

        var planos = await _db.MaintenancePlans.AsNoTracking()
            .Where(p => p.TenantId == tenantId
                        && (p.Status == PlanStatus.Overdue || p.Status == PlanStatus.DueSoon)
                        && (p.SnoozedUntil == null || p.SnoozedUntil < hoje))
            .Take(TetoDeVarredura)
            .ToListAsync(ct);
        if (planos.Count == 0) return;

        // VEI-07: só veículo Active entra em lembretes.
        var veiculoIds = planos.Select(p => p.VehicleId).Distinct().ToList();
        var veiculos = await _db.Vehicles.AsNoTracking()
            .Where(v => v.TenantId == tenantId && veiculoIds.Contains(v.Id) && v.Status == VehicleStatus.Active)
            .ToDictionaryAsync(v => v.Id, ct);
        if (veiculos.Count == 0) return;

        // Marketing exige opt-in registrado (RN-33; NOTIFICACOES §0 item 2).
        var clienteIds = veiculos.Values.Select(v => v.CustomerId).Distinct().ToList();
        var clientes = await _db.Customers.AsNoTracking()
            .Where(c => c.TenantId == tenantId && clienteIds.Contains(c.Id)
                        && c.IsActive && c.PhoneIsWhatsApp && c.WhatsAppMarketingAllowed)
            .Select(c => c.Id)
            .ToListAsync(ct);
        if (clientes.Count == 0) return;
        var podeFalar = clientes.ToHashSet();

        var tipos = await _db.MaintenanceTypes.AsNoTracking()
            .Where(t => t.TenantId == tenantId)
            .ToDictionaryAsync(t => t.Id, ct);

        // Recorrência de 30 dias por veículo (NOTIFICACOES §3), descartada ANTES do teto do lote: se
        // os já avisados entrassem na conta dos 30, um dia inteiro de lote poderia sair vazio e os
        // veículos seguintes nunca chegariam à vez.
        var jaAvisados = await _lembretes.EscoposNaJanelaAsync(tenantId, ReminderType.MaintenanceDue,
            ReminderService.JanelaDaPreventiva, agoraUtc, ct);

        // Um candidato por veículo: o item mais urgente que está dentro da janela de aviso.
        var candidatos = new List<(MaintenancePlan Plano, Vehicle Veiculo)>();
        foreach (var grupo in planos.GroupBy(p => p.VehicleId))
        {
            if (!veiculos.TryGetValue(grupo.Key, out var veiculo)) continue;
            if (!podeFalar.Contains(veiculo.CustomerId)) continue;
            if (jaAvisados.Contains(veiculo.Id)) continue;

            var escolhido = grupo
                .Where(p => DentroDaJanela(p, veiculo.CurrentMileage, hoje,
                    settings.MaintenanceReminderDaysBefore, settings.MaintenanceDueSoonKm))
                .OrderBy(p => p.Status == PlanStatus.Overdue ? 0 : 1)
                .ThenBy(p => Folga(p, veiculo.CurrentMileage, hoje))
                .FirstOrDefault();

            if (escolhido is not null) candidatos.Add((escolhido, veiculo));
        }

        if (candidatos.Count == 0) return;

        var criados = new List<Guid>();
        foreach (var (plano, veiculo) in candidatos.Take(MaximoPorDia))
        {
            ct.ThrowIfCancellationRequested();

            tipos.TryGetValue(plano.MaintenanceTypeId, out var tipo);
            var previsao = TextosDeLembrete.PrevisaoDaPreventiva(plano, veiculo.CurrentMileage, hoje);
            var nome = tipo?.Name ?? "Manutenção preventiva";

            var lembrete = await _lembretes.GarantirAsync(new NovoLembrete(
                TenantId: tenantId,
                Tipo: ReminderType.MaintenanceDue,
                CustomerId: veiculo.CustomerId,
                DueAtUtc: HorariosDeLembrete.ParaUtc(hoje, HorariosDeLembrete.HorarioDoLote, localNow, agoraUtc),
                DedupeKey: ChavesDeLembrete.Preventiva(veiculo.Id, hoje),
                Canal: ReminderChannel.Both,
                Mensagem: TextosDeLembrete.MotivoDaPreventiva(nome, previsao),
                Evento: ConstrutorDeEventosDeLembrete.Preventiva(plano, tipo, veiculo, veiculo.CustomerId, hoje),
                VehicleId: veiculo.Id,
                MaintenancePlanId: plano.Id), ct);

            if (lembrete is not null) criados.Add(lembrete.Id);
        }

        if (criados.Count == 0) return;

        // Um commit para o lote: os lembretes e os eventos maintenance.due saem na mesma transação.
        await _uow.CommitAsync(ct);

        await _lembretes.VincularMensagensAsync(tenantId, criados, ct);
        await _db.SaveChangesAsync(ct);

        _log.LogInformation("Preventiva: {Qtd} lembrete(s) gerado(s) no tenant {TenantId} ({Candidatos} veículo(s) na janela).",
            criados.Count, tenantId, candidatos.Count);
    }

    /// <summary>
    /// O item merece aviso HOJE? Vencido sempre; "vence em breve" só dentro de
    /// <c>MaintenanceReminderDaysBefore</c> dias ou <c>MaintenanceDueSoonKm</c> km (LEM-01: 15 dias
    /// ou 1.000 km) — o status <c>DueSoon</c> do módulo <c>manutencao</c> usa uma janela mais larga
    /// (30 dias), que serve à TELA, não à mensagem.
    /// </summary>
    public static bool DentroDaJanela(MaintenancePlan p, int kmAtual, DateOnly hoje, int diasAntes, int kmAntes)
    {
        if (p.Status == PlanStatus.Overdue) return true;
        if (p.NextDueAt is { } data && data.DayNumber - hoje.DayNumber <= diasAntes) return true;
        if (p.NextDueKm is { } km && kmAtual > 0 && km - kmAtual <= kmAntes) return true;
        return false;
    }

    /// <summary>Folga até vencer, em "dias equivalentes" — menor é mais urgente. Só para ordenar.</summary>
    private static int Folga(MaintenancePlan p, int kmAtual, DateOnly hoje)
    {
        var porData = p.NextDueAt is { } d ? d.DayNumber - hoje.DayNumber : int.MaxValue;
        // 40 km/dia é o DefaultDailyKm da tabela (DOMINIO §2.2); aqui é só para comparar, nunca
        // para prometer data ao cliente.
        var porKm = p.NextDueKm is { } km && kmAtual > 0 ? Math.Max(km - kmAtual, 0) / 40 : int.MaxValue;
        return Math.Min(porData, porKm);
    }
}
