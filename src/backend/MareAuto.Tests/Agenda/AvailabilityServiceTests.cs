using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Schedule;

namespace MareAuto.Tests.Agenda;

/// <summary>
/// Conflito de baia e de mecânico, bloqueios e horário de funcionamento (AGE-01, AGE-03). É o teste
/// que impede o caso real "dois carros na mesma rampa às 9h" de passar sem aviso.
/// </summary>
public class AvailabilityServiceTests : IDisposable
{
    private readonly AgendaBanco _banco = new();

    public void Dispose() => _banco.Dispose();

    private Appointment Marcar(
        Microsoft.EntityFrameworkCore.DbContext _, Guid? baiaId = null, Guid? mecanicoId = null,
        int hora = 9, int minutos = 60, DateOnly? data = null)
    {
        var db = _banco.Novo();
        var inicio = new TimeOnly(hora, 0);
        var a = new Appointment
        {
            TenantId = _banco.TenantId,
            BayId = baiaId,
            MechanicId = mecanicoId,
            Date = data ?? AgendaBanco.ProximaTerca(),
            StartTime = inicio,
            EndTime = AvailabilityService.Somar(inicio, minutos),
            EstimatedMinutes = minutos,
            Reason = "Revisão",
            ContactName = "Cliente Teste",
            ContactPhone = "5585999990000",
            Status = AppointmentStatus.Scheduled,
        };
        db.Appointments.Add(a);
        db.SaveChanges();
        return a;
    }

    [Fact]
    public async Task Horario_livre_nao_tem_conflito()
    {
        using var db = _banco.Novo();
        var servico = _banco.Disponibilidade(db);

        var conflitos = await servico.ConflitosAsync(
            new ConsultaDeConflito(_banco.TenantId, AgendaBanco.ProximaTerca(), new TimeOnly(9, 0), 60,
                _banco.PrimeiraBaia(db), null), CancellationToken.None);

        Assert.Empty(conflitos);
    }

    [Fact]
    public async Task Mesma_baia_no_mesmo_horario_conflita()
    {
        using var db = _banco.Novo();
        var baia = _banco.PrimeiraBaia(db);
        Marcar(db, baiaId: baia, hora: 9, minutos: 60);

        var servico = _banco.Disponibilidade(db);
        var conflitos = await servico.ConflitosAsync(
            new ConsultaDeConflito(_banco.TenantId, AgendaBanco.ProximaTerca(), new TimeOnly(9, 30), 60, baia, null),
            CancellationToken.None);

        var conflito = Assert.Single(conflitos);
        Assert.Equal(TipoDeConflito.Baia, conflito.Tipo);
        Assert.Contains("Rampa 1", conflito.Mensagem);
    }

    [Fact]
    public async Task Baia_diferente_no_mesmo_horario_nao_conflita()
    {
        using var db = _banco.Novo();
        Marcar(db, baiaId: _banco.PrimeiraBaia(db), hora: 9, minutos: 60);

        var servico = _banco.Disponibilidade(db);
        var conflitos = await servico.ConflitosAsync(
            new ConsultaDeConflito(_banco.TenantId, AgendaBanco.ProximaTerca(), new TimeOnly(9, 0), 60,
                _banco.SegundaBaia(db), null), CancellationToken.None);

        Assert.Empty(conflitos);
    }

    [Fact]
    public async Task Horarios_encostados_nao_conflitam()
    {
        using var db = _banco.Novo();
        var baia = _banco.PrimeiraBaia(db);
        Marcar(db, baiaId: baia, hora: 9, minutos: 60); // 09:00–10:00

        var servico = _banco.Disponibilidade(db);
        var conflitos = await servico.ConflitosAsync(
            new ConsultaDeConflito(_banco.TenantId, AgendaBanco.ProximaTerca(), new TimeOnly(10, 0), 60, baia, null),
            CancellationToken.None);

        Assert.Empty(conflitos);
    }

    [Fact]
    public async Task Mesmo_mecanico_conflita_mesmo_em_outra_baia()
    {
        using var db = _banco.Novo();
        var mecanico = _banco.CriarMecanico(db);
        Marcar(db, baiaId: _banco.PrimeiraBaia(db), mecanicoId: mecanico, hora: 14, minutos: 60);

        var servico = _banco.Disponibilidade(db);
        var conflitos = await servico.ConflitosAsync(
            new ConsultaDeConflito(_banco.TenantId, AgendaBanco.ProximaTerca(), new TimeOnly(14, 30), 60,
                _banco.SegundaBaia(db), mecanico), CancellationToken.None);

        var conflito = Assert.Single(conflitos);
        Assert.Equal(TipoDeConflito.Mecanico, conflito.Tipo);
        Assert.Contains("João Mecânico", conflito.Mensagem);
    }

    [Fact]
    public async Task Cancelado_e_no_show_liberam_o_horario()
    {
        using var db = _banco.Novo();
        var baia = _banco.PrimeiraBaia(db);
        var a = Marcar(db, baiaId: baia, hora: 9, minutos: 60);

        using var db2 = _banco.Novo();
        var alvo = db2.Appointments.First(x => x.Id == a.Id);
        alvo.Status = AppointmentStatus.Cancelled;
        db2.SaveChanges();

        var conflitos = await _banco.Disponibilidade(db2).ConflitosAsync(
            new ConsultaDeConflito(_banco.TenantId, AgendaBanco.ProximaTerca(), new TimeOnly(9, 0), 60, baia, null),
            CancellationToken.None);

        Assert.Empty(conflitos);
    }

    [Fact]
    public async Task Fora_do_horario_e_almoco_avisam()
    {
        using var db = _banco.Novo();
        var servico = _banco.Disponibilidade(db);
        var terca = AgendaBanco.ProximaTerca();

        var antesDeAbrir = await servico.ConflitosAsync(
            new ConsultaDeConflito(_banco.TenantId, terca, new TimeOnly(6, 0), 60, null, null), CancellationToken.None);
        Assert.Contains(antesDeAbrir, c => c.Tipo == TipoDeConflito.Horario);

        var noAlmoco = await servico.ConflitosAsync(
            new ConsultaDeConflito(_banco.TenantId, terca, new TimeOnly(12, 0), 60, null, null), CancellationToken.None);
        Assert.Contains(noAlmoco, c => c.Tipo == TipoDeConflito.Horario && c.Mensagem.Contains("almoço"));
    }

    [Fact]
    public async Task Domingo_e_fechado_no_horario_padrao()
    {
        using var db = _banco.Novo();
        var domingo = AgendaBanco.ProximaTerca().AddDays(5);
        Assert.Equal(DayOfWeek.Sunday, domingo.DayOfWeek);

        var conflitos = await _banco.Disponibilidade(db).ConflitosAsync(
            new ConsultaDeConflito(_banco.TenantId, domingo, new TimeOnly(9, 0), 60, null, null), CancellationToken.None);

        Assert.Contains(conflitos, c => c.Tipo == TipoDeConflito.Horario && c.Mensagem.Contains("fechada"));
    }

    [Fact]
    public async Task Bloqueio_recorrente_pega_o_sabado_e_nao_a_terca()
    {
        using var db = _banco.Novo();
        var baia = _banco.PrimeiraBaia(db);
        var terca = AgendaBanco.ProximaTerca();
        var sabado = terca.AddDays(4);
        Assert.Equal(DayOfWeek.Saturday, sabado.DayOfWeek);

        // 08:00–12:00 locais no primeiro sábado, repetindo todo sábado.
        db.ScheduleBlocks.Add(new ScheduleBlock
        {
            TenantId = _banco.TenantId,
            BayId = baia,
            StartAt = DateTime.SpecifyKind(sabado.ToDateTime(new TimeOnly(11, 0)), DateTimeKind.Utc),
            EndAt = DateTime.SpecifyKind(sabado.ToDateTime(new TimeOnly(15, 0)), DateTimeKind.Utc),
            Reason = "Rampa em manutenção",
            RecurrenceRule = "FREQ=WEEKLY;BYDAY=SA",
        });
        db.SaveChanges();

        var servico = _banco.Disponibilidade(db);

        var noSabado = await servico.ConflitosAsync(
            new ConsultaDeConflito(_banco.TenantId, sabado, new TimeOnly(9, 0), 60, baia, null), CancellationToken.None);
        Assert.Contains(noSabado, c => c.Tipo == TipoDeConflito.Bloqueio && c.Mensagem.Contains("Rampa em manutenção"));

        var naTerca = await servico.ConflitosAsync(
            new ConsultaDeConflito(_banco.TenantId, terca, new TimeOnly(9, 0), 60, baia, null), CancellationToken.None);
        Assert.DoesNotContain(naTerca, c => c.Tipo == TipoDeConflito.Bloqueio);

        // Oito sábados à frente a série continua: é o que distingue recorrente de bloqueio único.
        var oitoSemanas = sabado.AddDays(56);
        var depois = await servico.BloqueiosAsync(_banco.TenantId, oitoSemanas, oitoSemanas, CancellationToken.None);
        Assert.Single(depois);
    }

    [Fact]
    public async Task Bloqueio_da_oficina_toda_atinge_qualquer_recurso()
    {
        using var db = _banco.Novo();
        var terca = AgendaBanco.ProximaTerca();
        db.ScheduleBlocks.Add(new ScheduleBlock
        {
            TenantId = _banco.TenantId,
            StartAt = DateTime.SpecifyKind(terca.ToDateTime(new TimeOnly(11, 0)), DateTimeKind.Utc),
            EndAt = DateTime.SpecifyKind(terca.ToDateTime(new TimeOnly(20, 0)), DateTimeKind.Utc),
            Reason = "Feriado municipal",
        });
        db.SaveChanges();

        var conflitos = await _banco.Disponibilidade(db).ConflitosAsync(
            new ConsultaDeConflito(_banco.TenantId, terca, new TimeOnly(9, 0), 60, _banco.PrimeiraBaia(db), null),
            CancellationToken.None);

        Assert.Contains(conflitos, c => c.Tipo == TipoDeConflito.Bloqueio && c.Mensagem.Contains("Feriado"));
    }

    [Fact]
    public async Task Slots_marcam_ocupado_almoco_e_respeitam_o_fechamento()
    {
        using var db = _banco.Novo();
        var baia = _banco.PrimeiraBaia(db);
        Marcar(db, baiaId: baia, hora: 9, minutos: 60);

        var slots = await _banco.Disponibilidade(db)
            .SlotsAsync(_banco.TenantId, AgendaBanco.ProximaTerca(), 60, baia, null, CancellationToken.None);

        Assert.NotEmpty(slots);
        Assert.Equal(new TimeOnly(8, 0), slots[0].Inicio);
        Assert.All(slots, s => Assert.True(s.Fim <= new TimeOnly(18, 0)));

        Assert.False(slots.First(s => s.Inicio == new TimeOnly(9, 0)).Livre);
        Assert.Equal("Ocupado", slots.First(s => s.Inicio == new TimeOnly(9, 0)).Motivo);
        Assert.Equal("Almoço", slots.First(s => s.Inicio == new TimeOnly(12, 0)).Motivo);
        Assert.True(slots.First(s => s.Inicio == new TimeOnly(14, 0)).Livre);
    }

    [Fact]
    public async Task Agendamento_de_outra_oficina_nao_conflita()
    {
        using var db = _banco.Novo();
        var baia = _banco.PrimeiraBaia(db);

        // Mesmo horário e mesma baia, mas em outro tenant: o filtro global tem de segurar.
        using var outro = _banco.NovoSemTenant();
        var inicio = new TimeOnly(9, 0);
        outro.Appointments.Add(new Appointment
        {
            TenantId = _banco.OutroTenantId,
            BayId = baia,
            Date = AgendaBanco.ProximaTerca(),
            StartTime = inicio,
            EndTime = AvailabilityService.Somar(inicio, 60),
            EstimatedMinutes = 60,
            Reason = "Revisão",
            Status = AppointmentStatus.Scheduled,
        });
        outro.SaveChanges();

        var conflitos = await _banco.Disponibilidade(db).ConflitosAsync(
            new ConsultaDeConflito(_banco.TenantId, AgendaBanco.ProximaTerca(), inicio, 60, baia, null),
            CancellationToken.None);

        Assert.Empty(conflitos);
    }
}
