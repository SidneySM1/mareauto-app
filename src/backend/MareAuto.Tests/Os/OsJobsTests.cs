using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Messaging;
using MareAuto.Infrastructure.Services.ServiceOrders;
using MareAuto.Infrastructure.Services.ServiceOrders.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Os;

/// <summary>
/// Os três <c>IScheduledJob</c> do módulo (OS-10, OS-12, OS-16). O que cada teste prova é o MESMO
/// par de coisas: o job dispara quando a regra de tempo manda, e NÃO dispara de novo — reiniciar o
/// processo não pode virar uma enxurrada de mensagens para o cliente.
/// </summary>
public class OsJobsTests : IDisposable
{
    private readonly OsBanco _banco = new();

    public void Dispose() => _banco.Dispose();

    // ───────────────────────── prazo vencido (RN-32) ─────────────────────────

    /// <summary>
    /// "Prazo estourado" é aviso INTERNO (NOTIFICACOES §3, grupo Equipe): quem está atrasado é a
    /// oficina, e contar isso ao cliente que não perguntou nada só cria um problema que não existia.
    /// O mecânico atribuído recebe, porque é quem pode destravar a OS.
    ///
    /// São duas travas, e este teste cobre as duas: o evento não carrega <c>CustomerId</c> (sem isso
    /// o despachante não tem a quem mandar no WhatsApp do cliente) e a regra do catálogo não tem
    /// canal nem texto de cliente. Trocar qualquer uma das duas deixa este teste vermelho.
    /// </summary>
    [Fact]
    public async Task Prazo_vencido_avisa_a_equipe_e_o_mecanico_mas_nunca_o_cliente()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        await OsAsync(db, ServiceOrderStatus.InProgress, prazo: DateTime.UtcNow.AddHours(-3), mecanico: true);

        var job = new PromisedAtOverdueJob(db, s.Uow, s.Os, NullLogger<PromisedAtOverdueJob>.Instance);
        await job.RunAsync(_banco.TenantId, DateTime.Now, default);

        var evento = s.Despachante.Eventos.Single(e => e.EventKey == OsEventKeys.PromisedAtOverdue);
        Assert.Null(evento.CustomerId);
        Assert.NotEmpty((Guid[])evento.Variables[DomainEventKeys.DestinatariosUsuarios]!);

        var regra = MessagingSeedDefaults.Eventos.Single(e => e.Key == OsEventKeys.PromisedAtOverdue);
        Assert.Equal(MessagingSeedDefaults.GrupoEquipe, regra.Grupo);
        Assert.DoesNotContain(NotificationChannel.WhatsAppCustomer, regra.Canais);
        Assert.DoesNotContain(regra.Templates, t => t.Audiencia == Audience.Customer);
    }

    [Fact]
    public async Task Prazo_vencido_dispara_uma_vez_por_os()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = await OsAsync(db, ServiceOrderStatus.InProgress, prazo: DateTime.UtcNow.AddHours(-3));

        var job = new PromisedAtOverdueJob(db, s.Uow, s.Os, NullLogger<PromisedAtOverdueJob>.Instance);
        await job.RunAsync(_banco.TenantId, DateTime.Now, default);

        Assert.Contains(OsEventKeys.PromisedAtOverdue, s.Despachante.Chaves);

        // Segunda rodada: o sino já existe, nada novo sai.
        GravarNotificacao(db, os, OsEventKeys.PromisedAtOverdue);
        var s2 = _banco.Montar(db);
        var job2 = new PromisedAtOverdueJob(db, s2.Uow, s2.Os, NullLogger<PromisedAtOverdueJob>.Instance);
        await job2.RunAsync(_banco.TenantId, DateTime.Now, default);
        Assert.DoesNotContain(OsEventKeys.PromisedAtOverdue, s2.Despachante.Chaves);
    }

    [Fact]
    public async Task Prazo_dentro_da_tolerancia_não_dispara()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        // Tolerância padrão de 30 min: 10 min de atraso ainda não alerta.
        await OsAsync(db, ServiceOrderStatus.InProgress, prazo: DateTime.UtcNow.AddMinutes(-10));

        var job = new PromisedAtOverdueJob(db, s.Uow, s.Os, NullLogger<PromisedAtOverdueJob>.Instance);
        await job.RunAsync(_banco.TenantId, DateTime.Now, default);

        Assert.Empty(s.Despachante.Chaves);
    }

    [Fact]
    public async Task Cliente_aguardando_não_tem_tolerancia()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        await OsAsync(db, ServiceOrderStatus.InProgress, prazo: DateTime.UtcNow.AddMinutes(-5), clienteAguardando: true);

        var job = new PromisedAtOverdueJob(db, s.Uow, s.Os, NullLogger<PromisedAtOverdueJob>.Instance);
        await job.RunAsync(_banco.TenantId, DateTime.Now, default);

        Assert.Contains(OsEventKeys.PromisedAtOverdue, s.Despachante.Chaves);
    }

    [Fact]
    public async Task Os_pronta_ou_entregue_não_entra_no_alerta_de_prazo()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        await OsAsync(db, ServiceOrderStatus.Ready, prazo: DateTime.UtcNow.AddDays(-2), prontaEm: DateTime.UtcNow.AddDays(-1));
        await OsAsync(db, ServiceOrderStatus.Delivered, prazo: DateTime.UtcNow.AddDays(-3), entregueEm: DateTime.UtcNow.AddDays(-2));

        var job = new PromisedAtOverdueJob(db, s.Uow, s.Os, NullLogger<PromisedAtOverdueJob>.Instance);
        await job.RunAsync(_banco.TenantId, DateTime.Now, default);

        Assert.Empty(s.Despachante.Chaves);
    }

    // ───────────────────────── pronto não retirado (RN-31) ─────────────────────────

    [Fact]
    public async Task Pronto_há_mais_de_24h_dispara_o_aviso()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        await OsAsync(db, ServiceOrderStatus.Ready, prontaEm: DateTime.UtcNow.AddHours(-30));

        var job = new ReadyNotCollectedJob(db, s.Uow, s.Os, NullLogger<ReadyNotCollectedJob>.Instance);
        await job.RunAsync(_banco.TenantId, DateTime.Now, default);

        Assert.Contains(OsEventKeys.ReadyNotCollected, s.Despachante.Chaves);
    }

    [Fact]
    public async Task Pronto_há_poucas_horas_não_dispara()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        await OsAsync(db, ServiceOrderStatus.Ready, prontaEm: DateTime.UtcNow.AddHours(-5));

        var job = new ReadyNotCollectedJob(db, s.Uow, s.Os, NullLogger<ReadyNotCollectedJob>.Instance);
        await job.RunAsync(_banco.TenantId, DateTime.Now, default);

        Assert.Empty(s.Despachante.Chaves);
    }

    [Fact]
    public async Task Pronto_não_retirado_para_depois_de_tres_mensagens()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = await OsAsync(db, ServiceOrderStatus.Ready, prontaEm: DateTime.UtcNow.AddDays(-20));

        // Três mensagens já saíram, a última há 10 dias.
        for (var i = 0; i < ReadyNotCollectedJob.MaximoDeMensagens; i++)
            GravarOutbox(db, os, OsEventKeys.ReadyNotCollected, DateTime.UtcNow.AddDays(-10 - i));
        await db.SaveChangesAsync();

        var job = new ReadyNotCollectedJob(db, s.Uow, s.Os, NullLogger<ReadyNotCollectedJob>.Instance);
        await job.RunAsync(_banco.TenantId, DateTime.Now, default);

        Assert.Empty(s.Despachante.Chaves);
    }

    [Fact]
    public async Task Pronto_não_retirado_respeita_o_intervalo_de_tres_dias()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = await OsAsync(db, ServiceOrderStatus.Ready, prontaEm: DateTime.UtcNow.AddDays(-10));

        // Uma mensagem saiu ontem: ainda não é hora da próxima.
        GravarOutbox(db, os, OsEventKeys.ReadyNotCollected, DateTime.UtcNow.AddDays(-1));
        await db.SaveChangesAsync();

        var job = new ReadyNotCollectedJob(db, s.Uow, s.Os, NullLogger<ReadyNotCollectedJob>.Instance);
        await job.RunAsync(_banco.TenantId, DateTime.Now, default);
        Assert.Empty(s.Despachante.Chaves);

        // Com a última mensagem há 4 dias, sai a segunda.
        var antiga = await db.OutboxMessages.FirstAsync();
        antiga.CreatedAt = DateTime.UtcNow.AddDays(-4);
        await db.SaveChangesAsync();

        var s2 = _banco.Montar(db);
        var job2 = new ReadyNotCollectedJob(db, s2.Uow, s2.Os, NullLogger<ReadyNotCollectedJob>.Instance);
        await job2.RunAsync(_banco.TenantId, DateTime.Now, default);
        Assert.Contains(OsEventKeys.ReadyNotCollected, s2.Despachante.Chaves);
    }

    // ───────────────────────── OS parada (OS-16) ─────────────────────────

    [Fact]
    public async Task Os_parada_dispara_um_evento_agregado_às_nove_da_manha()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        await OsAsync(db, ServiceOrderStatus.InProgress, ultimaMudanca: DateTime.UtcNow.AddDays(-4));
        await OsAsync(db, ServiceOrderStatus.QuoteSent, ultimaMudanca: DateTime.UtcNow.AddDays(-3));

        var job = new StaleOsJob(db, s.Uow, s.Os, NullLogger<StaleOsJob>.Instance);
        await job.RunAsync(_banco.TenantId, Nove(), default);

        // UM evento para as duas OS (o template fala "{{resumo.qtdParadas}} OS sem movimento").
        var evento = Assert.Single(s.Despachante.Eventos.OfType<ServiceOrderStaleEvent>());
        Assert.Equal(2, evento.Variables["resumo.qtdParadas"]);
    }

    [Fact]
    public async Task Os_parada_não_dispara_fora_das_nove()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        await OsAsync(db, ServiceOrderStatus.InProgress, ultimaMudanca: DateTime.UtcNow.AddDays(-4));

        var job = new StaleOsJob(db, s.Uow, s.Os, NullLogger<StaleOsJob>.Instance);
        await job.RunAsync(_banco.TenantId, Nove().AddHours(5), default);

        Assert.Empty(s.Despachante.Chaves);
    }

    [Fact]
    public async Task Os_que_andou_hoje_e_os_fechadas_não_contam_como_paradas()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        await OsAsync(db, ServiceOrderStatus.InProgress, ultimaMudanca: DateTime.UtcNow.AddHours(-2));
        await OsAsync(db, ServiceOrderStatus.Delivered, ultimaMudanca: DateTime.UtcNow.AddDays(-30),
            entregueEm: DateTime.UtcNow.AddDays(-30));
        await OsAsync(db, ServiceOrderStatus.Cancelled, ultimaMudanca: DateTime.UtcNow.AddDays(-20));

        var job = new StaleOsJob(db, s.Uow, s.Os, NullLogger<StaleOsJob>.Instance);
        await job.RunAsync(_banco.TenantId, Nove(), default);

        Assert.Empty(s.Despachante.Chaves);
    }

    [Fact]
    public void Jobs_declaram_chave_e_intervalo()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);

        var prazo = new PromisedAtOverdueJob(db, s.Uow, s.Os, NullLogger<PromisedAtOverdueJob>.Instance);
        var pronto = new ReadyNotCollectedJob(db, s.Uow, s.Os, NullLogger<ReadyNotCollectedJob>.Instance);
        var parada = new StaleOsJob(db, s.Uow, s.Os, NullLogger<StaleOsJob>.Instance);

        Assert.Equal("os.promised_at_overdue", prazo.Key);
        Assert.Equal("os.ready_not_collected", pronto.Key);
        Assert.Equal("os.stale", parada.Key);

        foreach (var intervalo in new[] { prazo.Interval, pronto.Interval, parada.Interval })
            Assert.True(intervalo > TimeSpan.Zero);

        // Chaves distintas: o SchedulerWorker guarda a última execução por (tenant, chave).
        Assert.Equal(3, new[] { prazo.Key, pronto.Key, parada.Key }.Distinct().Count());
    }

    // ───────────────────────── apoio ─────────────────────────

    /// <summary>09:00 local — a hora em que o alerta de OS parada sai (OS-16).</summary>
    private static DateTime Nove() => DateTime.Today.AddHours(StaleOsJob.HoraDoAlerta);

    private async Task<ServiceOrder> OsAsync(AppDbContext db, ServiceOrderStatus status, DateTime? prazo = null,
        DateTime? prontaEm = null, DateTime? entregueEm = null, DateTime? ultimaMudanca = null, bool clienteAguardando = false,
        bool mecanico = false)
    {
        var os = new ServiceOrder
        {
            TenantId = _banco.TenantId,
            Number = await db.ServiceOrders.CountAsync() + 1,
            CustomerId = _banco.ClienteId,
            VehicleId = _banco.VeiculoId,
            Status = status,
            Origin = ServiceOrderOrigin.WalkIn,
            CustomerComplaint = "Barulho na frente ao frear",
            CustomerWaiting = clienteAguardando,
            LeadMechanicId = mecanico ? _banco.MecanicoId : null,
            MileageIn = 146_900,
            PromisedAt = prazo,
            ReadyAt = prontaEm,
            DeliveredAt = entregueEm,
            LastStatusChangeAt = ultimaMudanca ?? prontaEm ?? DateTime.UtcNow,
        };
        os.AtualizarSearchText("ABC1D23", "Sidney Mota", "Civic");
        db.ServiceOrders.Add(os);
        await db.SaveChangesAsync();
        return os;
    }

    private void GravarOutbox(AppDbContext db, ServiceOrder os, string eventKey, DateTime criadaEm) =>
        db.OutboxMessages.Add(new OutboxMessage
        {
            TenantId = _banco.TenantId,
            Channel = OutboxChannel.WhatsAppText,
            Destination = "5585999990000",
            Body = "aviso",
            EventKey = eventKey,
            EntityType = "ServiceOrder",
            EntityId = os.Id,
            CustomerId = os.CustomerId,
            DedupeKey = $"{eventKey}|{os.Id}|{criadaEm.Ticks}",
            ScheduledFor = criadaEm,
            Status = OutboxStatus.Sent,
            CreatedAt = criadaEm,
        });

    private void GravarNotificacao(AppDbContext db, ServiceOrder os, string eventKey)
    {
        db.Notifications.Add(new Notification
        {
            TenantId = _banco.TenantId,
            UserId = _banco.GerenteId,
            EventKey = eventKey,
            Title = "Prazo estourado",
            Body = "OS atrasada",
            EntityType = "ServiceOrder",
            EntityId = os.Id,
            Link = $"/os/{os.Id}",
            DedupeKey = $"{eventKey}|{os.Id}",
        });
        db.SaveChanges();
    }
}
