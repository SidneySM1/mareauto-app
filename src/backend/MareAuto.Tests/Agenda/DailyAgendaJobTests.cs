using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Services.Schedule;
using MareAuto.Infrastructure.Services.Schedule.Jobs;

namespace MareAuto.Tests.Agenda;

/// <summary>
/// <c>team.daily_agenda</c> (AGE-05; NOTIFICACOES §6): só às 07:30, uma vez por dia, e nunca com o
/// dia vazio — resumo vazio todo dia treina a equipe a ignorar o aviso.
/// </summary>
public class DailyAgendaJobTests : IDisposable
{
    private readonly AgendaBanco _banco = new();

    public void Dispose() => _banco.Dispose();

    private void MarcarParaHoje(int hora, string motivo, AppointmentStatus status = AppointmentStatus.Scheduled)
    {
        using var db = _banco.Novo();
        var inicio = new TimeOnly(hora, 0);
        db.Appointments.Add(new Appointment
        {
            TenantId = _banco.TenantId,
            Date = DateOnly.FromDateTime(DateTime.UtcNow),
            StartTime = inicio,
            EndTime = AvailabilityService.Somar(inicio, 60),
            EstimatedMinutes = 60,
            Reason = motivo,
            ContactName = "Rita Albuquerque",
            ContactPhone = "5585977776666",
            Status = status,
        });
        db.SaveChanges();
    }

    private static DateTime Hoje(int hora, int minuto) =>
        DateOnly.FromDateTime(DateTime.UtcNow).ToDateTime(new TimeOnly(hora, minuto));

    [Fact]
    public async Task Publica_o_resumo_as_0730()
    {
        MarcarParaHoje(8, "Troca de óleo");
        MarcarParaHoje(10, "Alinhamento");

        using var db = _banco.Novo();
        var uow = new UnitOfWorkFake(db);
        var job = new DailyAgendaJob(db, uow, new PortaFake());

        await job.RunAsync(_banco.TenantId, Hoje(7, 30), CancellationToken.None);

        var evento = Assert.Single(uow.Eventos);
        Assert.Equal(AgendaEventKeys.TeamDailyAgenda, evento.EventKey);
        Assert.Equal(2, evento.Variables["resumo.agendaQtd"]);

        var lista = Assert.IsType<string>(evento.Variables["resumo.agendaLista"]);
        Assert.Contains("08:00 Rita — Troca de óleo", lista);
        Assert.Contains("10:00 Rita — Alinhamento", lista);
        Assert.Equal("2 em execução", evento.Variables["resumo.patio"]);
    }

    [Fact]
    public async Task Fora_da_janela_nao_publica()
    {
        MarcarParaHoje(8, "Troca de óleo");

        using var db = _banco.Novo();
        var uow = new UnitOfWorkFake(db);
        var job = new DailyAgendaJob(db, uow, new PortaFake());

        await job.RunAsync(_banco.TenantId, Hoje(6, 0), CancellationToken.None);
        await job.RunAsync(_banco.TenantId, Hoje(9, 0), CancellationToken.None);

        Assert.Empty(uow.Eventos);
    }

    [Fact]
    public async Task Dia_vazio_nao_publica()
    {
        using var db = _banco.Novo();
        var uow = new UnitOfWorkFake(db);
        var job = new DailyAgendaJob(db, uow, new PortaFake());

        await job.RunAsync(_banco.TenantId, Hoje(7, 35), CancellationToken.None);

        Assert.Empty(uow.Eventos);
    }

    [Fact]
    public async Task Cancelado_e_no_show_ficam_fora_do_resumo()
    {
        MarcarParaHoje(8, "Troca de óleo");
        MarcarParaHoje(11, "Cancelado", AppointmentStatus.Cancelled);
        MarcarParaHoje(13, "Faltou", AppointmentStatus.NoShow);

        using var db = _banco.Novo();
        var uow = new UnitOfWorkFake(db);
        var job = new DailyAgendaJob(db, uow, new PortaFake());

        await job.RunAsync(_banco.TenantId, Hoje(7, 30), CancellationToken.None);

        var evento = Assert.Single(uow.Eventos);
        Assert.Equal(1, evento.Variables["resumo.agendaQtd"]);
    }

    [Fact]
    public void Patio_vazio_tem_frase_propria()
    {
        Assert.Equal("sem carros no pátio", DailyAgendaJob.MontarPatio(new Dictionary<ServiceOrderStatus, int>()));
        Assert.Equal("sem carros no pátio", DailyAgendaJob.MontarPatio(
            new Dictionary<ServiceOrderStatus, int> { [ServiceOrderStatus.Ready] = 0 }));
        Assert.Equal("1 recebido(s), 2 aguardando peças", DailyAgendaJob.MontarPatio(
            new Dictionary<ServiceOrderStatus, int>
            {
                [ServiceOrderStatus.WaitingParts] = 2,
                [ServiceOrderStatus.CheckedIn] = 1,
            }));
    }

    [Fact]
    public void Lista_longa_resume_com_e_mais_n()
    {
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var agendamentos = Enumerable.Range(8, 10)
            .Select(h => new Appointment
            {
                Date = hoje,
                StartTime = new TimeOnly(h, 0),
                EndTime = new TimeOnly(h + 1, 0),
                Reason = "Revisão",
                ContactName = $"Cliente {h}",
            })
            .ToList();

        var texto = DailyAgendaJob.MontarLista(agendamentos, new Dictionary<Guid, string>(), new Dictionary<Guid, string>());

        Assert.Contains("e mais 2", texto);
        Assert.Equal(DailyAgendaJob.MaximoNoTexto, texto.Split(" · ").Length - 1);
    }
}
