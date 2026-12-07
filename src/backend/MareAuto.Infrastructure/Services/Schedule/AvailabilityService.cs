using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Schedule;

/// <summary>Tipo de conflito que a agenda sabe detectar (AGE-01, AGE-03).</summary>
public enum TipoDeConflito
{
    /// <summary>Outro agendamento na mesma baia no mesmo horário.</summary>
    Baia,

    /// <summary>Outro agendamento com o mesmo mecânico.</summary>
    Mecanico,

    /// <summary>Período bloqueado (rampa em manutenção, férias, feriado).</summary>
    Bloqueio,

    /// <summary>Fora do horário de funcionamento ou dentro do almoço.</summary>
    Horario,
}

/// <summary>Um conflito, já em português, para virar <c>avisos[]</c> na resposta.</summary>
public sealed record ConflitoDeAgenda(TipoDeConflito Tipo, string Mensagem, Guid? AgendamentoId = null, Guid? BloqueioId = null);

/// <summary>
/// Pedido de verificação: o horário que se quer marcar e os recursos envolvidos.
/// <c>IgnorarAgendamentoId</c> é o agendamento em edição — ele não conflita consigo mesmo.
/// </summary>
public sealed record ConsultaDeConflito(
    Guid TenantId,
    DateOnly Data,
    TimeOnly Inicio,
    int Minutos,
    Guid? BaiaId,
    Guid? MecanicoId,
    Guid? FilialId = null,
    Guid? IgnorarAgendamentoId = null);

/// <summary>Faixa de 30 min da grade do dia.</summary>
public sealed record SlotDaAgenda(TimeOnly Inicio, TimeOnly Fim, bool Livre, string? Motivo);

/// <summary>Bloqueio já expandido para um dia, em hora local.</summary>
public sealed record BloqueioDoDia(
    Guid Id, DateOnly Data, TimeOnly Inicio, TimeOnly Fim, string Motivo,
    Guid? BaiaId, Guid? MecanicoId, bool OficinaToda, bool Recorrente);

/// <summary>
/// Conflitos e disponibilidade da agenda (PLANO §3.9; AGE-01, AGE-03). Fonte única: o endpoint, o
/// cálculo de slots e o serviço de agendamento perguntam todos aqui, para "pode marcar?" ter uma
/// resposta só.
///
/// Sobre-reserva NÃO é bloqueada aqui: este serviço só RELATA os conflitos. Quem decide entre
/// <c>200</c> com avisos e <c>409 conflito_agenda</c> é o endpoint, pela permissão
/// <c>agenda.sobre_reservar</c> e pelo <c>forcar</c> (API §10).
/// </summary>
public interface IAvailabilityService
{
    Task<IReadOnlyList<ConflitoDeAgenda>> ConflitosAsync(ConsultaDeConflito consulta, CancellationToken ct);

    /// <summary>Grade de 30 min do dia com o que está livre para o recurso pedido.</summary>
    Task<IReadOnlyList<SlotDaAgenda>> SlotsAsync(
        Guid tenantId, DateOnly data, int minutos, Guid? baiaId, Guid? mecanicoId, CancellationToken ct);

    /// <summary>Bloqueios do período, com os recorrentes já expandidos dia a dia.</summary>
    Task<IReadOnlyList<BloqueioDoDia>> BloqueiosAsync(Guid tenantId, DateOnly de, DateOnly ate, CancellationToken ct);

    /// <summary>Horário de funcionamento por dia da semana (0–6); dia sem linha vira "fechado".</summary>
    Task<IReadOnlyDictionary<int, WorkingHours>> HorariosAsync(Guid tenantId, Guid? filialId, CancellationToken ct);

    /// <summary>Fuso da oficina (as horas da agenda são locais).</summary>
    Task<TimeZoneInfo> FusoAsync(Guid tenantId, CancellationToken ct);
}

public sealed class AvailabilityService : IAvailabilityService
{
    /// <summary>A agenda desenha linhas de 30 min (TELAS §3.12), então a grade é de 30 min.</summary>
    public const int PassoEmMinutos = 30;

    public const int DuracaoPadraoEmMinutos = 60;

    private readonly AppDbContext _db;

    public AvailabilityService(AppDbContext db) => _db = db;

    public async Task<TimeZoneInfo> FusoAsync(Guid tenantId, CancellationToken ct)
    {
        var tz = await _db.Tenants.AsNoTracking().IgnoreQueryFilters()
            .Where(t => t.Id == tenantId).Select(t => t.Timezone).FirstOrDefaultAsync(ct);
        return FusoHorario.Obter(tz);
    }

    public async Task<IReadOnlyDictionary<int, WorkingHours>> HorariosAsync(Guid tenantId, Guid? filialId, CancellationToken ct)
    {
        var todos = await _db.WorkingHours.AsNoTracking()
            .Where(h => h.TenantId == tenantId)
            .ToListAsync(ct);

        // "Sem filial pedida" NÃO pode significar "sem horário nenhum". A oficina de uma unidade só
        // tem as 7 linhas gravadas NA FILIAL PADRÃO — é o que a seed e o "restaurar padrão" das
        // Configurações fazem —, e o filtro abaixo descartaria todas quando `filialId` é nulo.
        // Era este o defeito: `GET /api/agenda/disponibilidade` devolvia `slots: []` sempre e o link
        // público de agendamento (AGE-06) mostrava a oficina FECHADA todos os dias. Passou por toda a
        // suíte porque o banco de teste não cria filial, e aí as linhas nascem com `BranchId` nulo.
        if (filialId is null && todos.Count > 0 && todos.TrueForAll(h => h.BranchId is not null))
            filialId = await _db.Branches.AsNoTracking()
                .Where(b => b.TenantId == tenantId && b.IsDefault)
                .Select(b => (Guid?)b.Id)
                .FirstOrDefaultAsync(ct);

        // Linha da filial pedida ganha da linha geral (BranchId nulo), que é o padrão da oficina.
        return todos
            .Where(h => h.BranchId == null || h.BranchId == filialId)
            .GroupBy(h => h.DayOfWeek)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(h => h.BranchId == filialId && filialId != null).First());
    }

    public async Task<IReadOnlyList<BloqueioDoDia>> BloqueiosAsync(Guid tenantId, DateOnly de, DateOnly ate, CancellationToken ct)
    {
        var fuso = await FusoAsync(tenantId, ct);

        // Janela generosa em UTC: um bloqueio único só interessa se cruzar o período; os recorrentes
        // precisam ser lidos mesmo começando muito antes, por isso vêm todos (o filtro é na expansão).
        var deUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(de.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified), fuso);
        var ateUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(ate.AddDays(1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified), fuso);

        var candidatos = await _db.ScheduleBlocks.AsNoTracking()
            .Where(b => b.TenantId == tenantId && (b.RecurrenceRule != null || (b.StartAt < ateUtc && b.EndAt > deUtc)))
            .ToListAsync(ct);

        var resultado = new List<BloqueioDoDia>();
        foreach (var bloqueio in candidatos)
        {
            var inicioLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(bloqueio.StartAt, DateTimeKind.Utc), fuso);
            var fimLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(bloqueio.EndAt, DateTimeKind.Utc), fuso);

            foreach (var oc in RecurrenceParser.Expandir(inicioLocal, fimLocal, bloqueio.RecurrenceRule, de, ate))
            {
                // Bloqueio que cruza a meia-noite é recortado no dia: a agenda desenha por dia.
                var data = oc.Data;
                if (data < de || data > ate) continue;
                var ini = TimeOnly.FromDateTime(oc.Inicio);
                var fim = oc.Fim.Date > oc.Inicio.Date ? TimeOnly.MaxValue : TimeOnly.FromDateTime(oc.Fim);

                resultado.Add(new BloqueioDoDia(
                    bloqueio.Id, data, ini, fim, bloqueio.Reason,
                    bloqueio.BayId, bloqueio.MechanicId, bloqueio.OficinaToda,
                    bloqueio.RecurrenceRule is not null));
            }
        }

        return resultado.OrderBy(b => b.Data).ThenBy(b => b.Inicio).ToList();
    }

    public async Task<IReadOnlyList<ConflitoDeAgenda>> ConflitosAsync(ConsultaDeConflito c, CancellationToken ct)
    {
        var minutos = c.Minutos > 0 ? c.Minutos : DuracaoPadraoEmMinutos;
        var inicio = c.Inicio;
        var fim = Somar(inicio, minutos);
        var conflitos = new List<ConflitoDeAgenda>();

        // ── Horário de funcionamento ───────────────────────────────────────
        var horarios = await HorariosAsync(c.TenantId, c.FilialId, ct);
        var dia = (int)c.Data.DayOfWeek;
        if (!horarios.TryGetValue(dia, out var horario) || horario.IsClosed || horario.OpensAt is null || horario.ClosesAt is null)
        {
            conflitos.Add(new ConflitoDeAgenda(TipoDeConflito.Horario,
                $"A oficina está fechada em {c.Data:dd/MM} ({NomeDoDia(c.Data.DayOfWeek)})."));
        }
        else
        {
            if (inicio < horario.OpensAt.Value || fim > horario.ClosesAt.Value)
                conflitos.Add(new ConflitoDeAgenda(TipoDeConflito.Horario,
                    $"Fora do horário de {c.Data:dd/MM}: a oficina abre {horario.OpensAt:HH\\:mm} e fecha {horario.ClosesAt:HH\\:mm}."));

            if (horario.BreakStart is { } almocoIni && horario.BreakEnd is { } almocoFim
                && Sobrepoe(inicio, fim, almocoIni, almocoFim))
                conflitos.Add(new ConflitoDeAgenda(TipoDeConflito.Horario,
                    $"Esse horário cai no almoço ({almocoIni:HH\\:mm} às {almocoFim:HH\\:mm})."));
        }

        // ── Bloqueios ──────────────────────────────────────────────────────
        foreach (var b in await BloqueiosAsync(c.TenantId, c.Data, c.Data, ct))
        {
            var atinge = b.OficinaToda
                || (b.BaiaId is not null && b.BaiaId == c.BaiaId)
                || (b.MecanicoId is not null && b.MecanicoId == c.MecanicoId);
            if (!atinge || !Sobrepoe(inicio, fim, b.Inicio, b.Fim)) continue;

            conflitos.Add(new ConflitoDeAgenda(TipoDeConflito.Bloqueio,
                $"{b.Motivo} ({b.Inicio:HH\\:mm} às {b.Fim:HH\\:mm}).", BloqueioId: b.Id));
        }

        // ── Baia e mecânico ────────────────────────────────────────────────
        if (c.BaiaId is not null || c.MecanicoId is not null)
        {
            var doDia = await AgendamentosDoDiaAsync(c.TenantId, c.Data, ct);
            var baias = await NomesDeBaiaAsync(c.TenantId, ct);
            var pessoas = await NomesDeMecanicoAsync(c.TenantId, ct);

            foreach (var a in doDia)
            {
                if (a.Id == c.IgnorarAgendamentoId) continue;
                if (!Sobrepoe(inicio, fim, a.StartTime, a.EndTime)) continue;

                if (c.BaiaId is not null && a.BayId == c.BaiaId)
                    conflitos.Add(new ConflitoDeAgenda(TipoDeConflito.Baia,
                        $"{(baias.TryGetValue(c.BaiaId.Value, out var nb) ? nb : "A baia")} já tem horário das " +
                        $"{a.StartTime:HH\\:mm} às {a.EndTime:HH\\:mm}.", AgendamentoId: a.Id));

                if (c.MecanicoId is not null && a.MechanicId == c.MecanicoId)
                    conflitos.Add(new ConflitoDeAgenda(TipoDeConflito.Mecanico,
                        $"{(pessoas.TryGetValue(c.MecanicoId.Value, out var nm) ? nm : "O mecânico")} já tem horário das " +
                        $"{a.StartTime:HH\\:mm} às {a.EndTime:HH\\:mm}.", AgendamentoId: a.Id));
            }
        }

        return conflitos;
    }

    public async Task<IReadOnlyList<SlotDaAgenda>> SlotsAsync(
        Guid tenantId, DateOnly data, int minutos, Guid? baiaId, Guid? mecanicoId, CancellationToken ct)
    {
        var duracao = minutos > 0 ? minutos : DuracaoPadraoEmMinutos;
        var horarios = await HorariosAsync(tenantId, null, ct);
        if (!horarios.TryGetValue((int)data.DayOfWeek, out var horario)
            || horario.IsClosed || horario.OpensAt is null || horario.ClosesAt is null)
            return [];

        var ocupados = (await AgendamentosDoDiaAsync(tenantId, data, ct))
            .Where(a => (baiaId is null && mecanicoId is null)
                        || (baiaId is not null && a.BayId == baiaId)
                        || (mecanicoId is not null && a.MechanicId == mecanicoId))
            .ToList();

        var bloqueios = (await BloqueiosAsync(tenantId, data, data, ct))
            .Where(b => b.OficinaToda
                        || (b.BaiaId is not null && b.BaiaId == baiaId)
                        || (b.MecanicoId is not null && b.MecanicoId == mecanicoId))
            .ToList();

        var slots = new List<SlotDaAgenda>();
        var abre = horario.OpensAt.Value;
        var fecha = horario.ClosesAt.Value;

        for (var hora = abre; Somar(hora, duracao) <= fecha; hora = Somar(hora, PassoEmMinutos))
        {
            var fimSlot = Somar(hora, duracao);
            string? motivo = null;

            if (horario.BreakStart is { } ai && horario.BreakEnd is { } af && Sobrepoe(hora, fimSlot, ai, af))
                motivo = "Almoço";

            if (motivo is null)
            {
                var bloqueio = bloqueios.FirstOrDefault(b => Sobrepoe(hora, fimSlot, b.Inicio, b.Fim));
                if (bloqueio is not null) motivo = bloqueio.Motivo;
            }

            if (motivo is null && ocupados.Any(a => Sobrepoe(hora, fimSlot, a.StartTime, a.EndTime)))
                motivo = "Ocupado";

            slots.Add(new SlotDaAgenda(hora, fimSlot, motivo is null, motivo));
            // Guarda contra horário mal cadastrado (fecha antes de abrir) virar laço infinito.
            if (slots.Count > 200) break;
        }

        return slots;
    }

    // ───────────────────────── Apoio ─────────────────────────

    /// <summary>Agendamentos que ocupam agenda no dia (cancelado e no-show liberam o horário).</summary>
    private Task<List<Appointment>> AgendamentosDoDiaAsync(Guid tenantId, DateOnly data, CancellationToken ct) =>
        _db.Appointments.AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.Date == data
                        && a.Status != AppointmentStatus.Cancelled && a.Status != AppointmentStatus.NoShow)
            .ToListAsync(ct);

    private async Task<Dictionary<Guid, string>> NomesDeBaiaAsync(Guid tenantId, CancellationToken ct) =>
        await _db.Bays.AsNoTracking().Where(b => b.TenantId == tenantId)
            .ToDictionaryAsync(b => b.Id, b => b.Name, ct);

    private async Task<Dictionary<Guid, string>> NomesDeMecanicoAsync(Guid tenantId, CancellationToken ct) =>
        await _db.AppUsers.AsNoTracking().Where(u => u.TenantId == tenantId)
            .ToDictionaryAsync(u => u.Id, u => u.Name, ct);

    /// <summary>Soma minutos sem estourar a meia-noite (23:59 é o teto da grade do dia).</summary>
    public static TimeOnly Somar(TimeOnly hora, int minutos)
    {
        var total = hora.Hour * 60 + hora.Minute + minutos;
        return total >= 24 * 60 ? new TimeOnly(23, 59) : new TimeOnly(total / 60, total % 60);
    }

    /// <summary>Sobreposição de intervalos meio-abertos: encostar não é conflito (10:00–11:00 e 11:00–12:00 convivem).</summary>
    public static bool Sobrepoe(TimeOnly aInicio, TimeOnly aFim, TimeOnly bInicio, TimeOnly bFim) =>
        aInicio < bFim && bInicio < aFim;

    public static string NomeDoDia(DayOfWeek dia) => dia switch
    {
        DayOfWeek.Sunday => "domingo",
        DayOfWeek.Monday => "segunda",
        DayOfWeek.Tuesday => "terça",
        DayOfWeek.Wednesday => "quarta",
        DayOfWeek.Thursday => "quinta",
        DayOfWeek.Friday => "sexta",
        _ => "sábado",
    };
}
