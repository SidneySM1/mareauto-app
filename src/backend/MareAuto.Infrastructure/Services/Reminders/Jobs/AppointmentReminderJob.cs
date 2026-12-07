using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Reminders.Jobs;

/// <summary>
/// <c>appointment.reminder_24h</c> (AGE-04; LEM-01; NOTIFICACOES §3): "amanhã, às 08:00, seu Civic
/// tem horário na oficina". A agenda publica <c>appointment.created</c>, <c>confirmed</c>,
/// <c>no_show</c> e <c>rescheduled_or_cancelled</c>; o de 24 h é deste módulo porque depende de
/// TEMPO, não de uma mutação.
///
/// <b>Duas marcas de idempotência, e as duas são necessárias:</b>
/// <list type="bullet">
///   <item><c>Appointment.ReminderSentAt</c> — é o campo que a própria agenda declara para isto
///   ("marcado pelo <c>AppointmentReminderJob</c> do módulo lembretes"), e é o que impede a releitura
///   do mesmo agendamento a cada tick de 15 min;</item>
///   <item><c>Reminder.DedupeKey</c> = <c>AppointmentReminder|{agendamentoId}|-</c> — a trava dura do
///   índice único, que vale mesmo se dois processos lerem o agendamento no mesmo instante.</item>
/// </list>
/// A marca é gravada no MESMO <c>AppDbContext</c>, antes do <c>CommitAsync</c>: se a transação
/// voltar atrás, nem o lembrete nem a marca existem, e o próximo tick tenta de novo.
///
/// Agendamento só com nome e telefone (sem <c>CustomerId</c>) fica de fora: sem cliente cadastrado
/// não há consentimento registrado para checar, e o despachante não tem a quem resolver o telefone.
/// </summary>
public sealed class AppointmentReminderJob : IScheduledJob
{
    /// <summary>Antecedência do aviso (NOTIFICACOES §3: <c>appointment.reminder_24h</c>).</summary>
    public static readonly TimeSpan Antecedencia = TimeSpan.FromHours(24);

    /// <summary>Teto por execução.</summary>
    public const int MaximoPorExecucao = 100;

    private readonly AppDbContext _db;
    private readonly IReminderService _lembretes;
    private readonly IUnitOfWork _uow;
    private readonly ILogger<AppointmentReminderJob> _log;
    private readonly TimeProvider _relogio;

    public AppointmentReminderJob(AppDbContext db, IReminderService lembretes, IUnitOfWork uow,
        ILogger<AppointmentReminderJob> log, TimeProvider? relogio = null)
    {
        _db = db;
        _lembretes = lembretes;
        _uow = uow;
        _log = log;
        _relogio = relogio ?? TimeProvider.System;
    }

    public string Key => "reminders.appointment_24h";

    /// <summary>
    /// 15 min: o aviso não precisa cair no minuto exato (a janela de envio do cliente já desloca o
    /// horário), mas precisa sair no dia anterior.
    /// </summary>
    public TimeSpan Interval => TimeSpan.FromMinutes(15);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        var agoraUtc = _relogio.GetUtcNow().UtcDateTime;
        var hoje = HorariosDeLembrete.DiaLocal(localNow);
        var amanha = hoje.AddDays(1);
        var limite = localNow.Add(Antecedencia);

        // `Date` e `StartTime` são locais (DOMINIO §2.9), então o recorte em SQL é por DIA — hoje e
        // amanhã — e o "faltam 24 h" é conferido em memória, onde o instante local existe inteiro.
        var candidatos = await _db.Appointments
            .Where(a => a.TenantId == tenantId
                        && a.CustomerId != null
                        && a.ReminderSentAt == null
                        && (a.Status == AppointmentStatus.Scheduled || a.Status == AppointmentStatus.Confirmed)
                        && a.Date >= hoje && a.Date <= amanha)
            .OrderBy(a => a.Date).ThenBy(a => a.StartTime)
            .Take(MaximoPorExecucao)
            .ToListAsync(ct);
        if (candidatos.Count == 0) return;

        var naJanela = candidatos
            .Where(a =>
            {
                var inicio = a.Date.ToDateTime(a.StartTime);
                return inicio > localNow && inicio <= limite;
            })
            .ToList();
        if (naJanela.Count == 0) return;

        // Transacional: o lembrete é parte do atendimento marcado, não marketing.
        var clienteIds = naJanela.Select(a => a.CustomerId!.Value).Distinct().ToList();
        var podeFalar = (await _db.Customers.AsNoTracking()
            .Where(c => c.TenantId == tenantId && clienteIds.Contains(c.Id)
                        && c.PhoneIsWhatsApp && c.WhatsAppTransactionalAllowed)
            .Select(c => c.Id)
            .ToListAsync(ct)).ToHashSet();

        var veiculoIds = naJanela.Where(a => a.VehicleId != null).Select(a => a.VehicleId!.Value).Distinct().ToList();
        Dictionary<Guid, Vehicle> veiculos = [];
        if (veiculoIds.Count > 0)
            veiculos = await _db.Vehicles.AsNoTracking()
                .Where(v => v.TenantId == tenantId && veiculoIds.Contains(v.Id))
                .ToDictionaryAsync(v => v.Id, ct);

        var criados = new List<Guid>();
        foreach (var agendamento in naJanela)
        {
            ct.ThrowIfCancellationRequested();

            var clienteId = agendamento.CustomerId!.Value;
            if (!podeFalar.Contains(clienteId))
            {
                // Sem consentimento a mensagem não sai; marcar evita reavaliar o mesmo agendamento a
                // cada 15 min até a hora chegar. A agenda continua mostrando o horário normalmente.
                agendamento.ReminderSentAt = agoraUtc;
                continue;
            }

            Vehicle? veiculo = null;
            if (agendamento.VehicleId is { } vid) veiculos.TryGetValue(vid, out veiculo);

            var lembrete = await _lembretes.GarantirAsync(new NovoLembrete(
                TenantId: tenantId,
                Tipo: ReminderType.AppointmentReminder,
                CustomerId: clienteId,
                DueAtUtc: HorariosDeLembrete.ParaUtc(agendamento.Date.ToDateTime(agendamento.StartTime), localNow, agoraUtc),
                DedupeKey: ChavesDeLembrete.Agendamento(agendamento.Id),
                Canal: ReminderChannel.WhatsApp,
                Mensagem: TextosDeLembrete.MotivoDoAgendamento(agendamento.StartTime,
                    veiculo is null ? null : TextosDeLembrete.Veiculo(veiculo)),
                Evento: ConstrutorDeEventosDeLembrete.Agendamento(agendamento, veiculo),
                VehicleId: agendamento.VehicleId,
                ServiceOrderId: agendamento.ServiceOrderId,
                AppointmentId: agendamento.Id), ct);

            // A marca vai junto com o lembrete, na mesma transação.
            agendamento.ReminderSentAt = agoraUtc;
            if (lembrete is not null) criados.Add(lembrete.Id);
        }

        await _uow.CommitAsync(ct);

        if (criados.Count == 0) return;

        await _lembretes.VincularMensagensAsync(tenantId, criados, ct);
        await _db.SaveChangesAsync(ct);

        _log.LogInformation("Agendamento: {Qtd} lembrete(s) de 24 h gerado(s) no tenant {TenantId}.", criados.Count, tenantId);
    }
}
