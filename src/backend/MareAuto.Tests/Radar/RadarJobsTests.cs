using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Services.Radar;
using MareAuto.Infrastructure.Services.Radar.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Radar;

/// <summary>
/// Os três <c>IScheduledJob</c> do Radar (RAD-06; IA.md §9 passos 2 e 12). Sem eles o módulo
/// funciona só enquanto alguém está olhando: sugestão vencida ficaria no deck, ninguém saberia que
/// o cliente não respondeu, e a OS em Contato nunca seria encerrada.
/// </summary>
public class RadarJobsTests
{
    [Fact]
    public async Task Expiracao_marca_vencidas_e_devolve_adiadas()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Sugestao(db, expiraEm: RadarBanco.AgoraUtc.AddHours(-3));
        await db.SaveChangesAsync();

        var job = new RadarExpirationJob(db, s.Fila, NullLogger<RadarExpirationJob>.Instance);
        Assert.Equal("radar.expiration", job.Key);
        Assert.Equal(TimeSpan.FromHours(1), job.Interval);

        await job.RunAsync(banco.TenantId, RadarBanco.AgoraUtc, default);

        var sugestao = await db.RadarSuggestions.AsNoTracking().SingleAsync();
        Assert.Equal(RadarSuggestionStatus.Expired, sugestao.Status);
    }

    [Fact]
    public async Task Expiracao_nao_faz_nada_com_o_modulo_desligado()
    {
        using var banco = new RadarBanco(ajustarSettings: s => s.RadarEnabled = false);
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Sugestao(db, expiraEm: RadarBanco.AgoraUtc.AddHours(-3));
        await db.SaveChangesAsync();

        await new RadarExpirationJob(db, s.Fila, NullLogger<RadarExpirationJob>.Instance)
            .RunAsync(banco.TenantId, RadarBanco.AgoraUtc, default);

        var sugestao = await db.RadarSuggestions.AsNoTracking().SingleAsync();
        Assert.Equal(RadarSuggestionStatus.Queued, sugestao.Status);
    }

    // ───────────────────────── Sem resposta ─────────────────────────

    [Fact]
    public async Task Sem_resposta_apos_72h_publica_radar_no_reply_para_a_fila_da_os()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = OsEmContato(banco, db, 1301, horasAtras: 80, fila: UserRole.Sales, responsavel: banco.ComercialId);
        var sugestao = banco.Sugestao(db, status: RadarSuggestionStatus.Matched);
        sugestao.DecidedAt = RadarBanco.AgoraUtc.AddHours(-80);
        sugestao.ServiceOrderId = os.Id;
        sugestao.OutboxMessageId = banco.MensagemDeMarketing(db, 3).Id;
        await db.SaveChangesAsync();

        var job = new RadarNoReplyJob(db, s.Uow, NullLogger<RadarNoReplyJob>.Instance, s.Relogio);
        await job.RunAsync(banco.TenantId, RadarBanco.AgoraUtc, default);

        Assert.Equal(1, s.Despachante.Quantos(RadarEventKeys.NoReply));
        var evento = s.Despachante.Primeiro(RadarEventKeys.NoReply)!;
        Assert.Equal(os.Id, evento.EntityId);
        Assert.Equal("Sidney", evento.Variables["cliente.primeiroNome"]);
        Assert.Contains("Civic", evento.Variables["veiculo.modelo"]!.ToString());
        // A fila da OS entra como papel extra, porque o catálogo tem Roles vazio neste evento.
        Assert.Equal(new[] { nameof(UserRole.Sales) }, (string[])evento.Variables[DomainEventKeys.DestinatariosPapeis]!);
        Assert.Equal(banco.ComercialId, evento.Variables[DomainEventKeys.DestinatariosUsuarios]);
        // Fala com a equipe: não leva cliente, senão o despachante procuraria telefone e consentimento.
        Assert.Null(evento.CustomerId);
    }

    [Fact]
    public async Task Cliente_que_respondeu_nao_gera_aviso()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = OsEmContato(banco, db, 1302, horasAtras: 90);
        os.CustomerRepliedAt = RadarBanco.AgoraUtc.AddHours(-2);
        var sugestao = banco.Sugestao(db, status: RadarSuggestionStatus.Matched);
        sugestao.DecidedAt = RadarBanco.AgoraUtc.AddHours(-90);
        sugestao.ServiceOrderId = os.Id;
        sugestao.OutboxMessageId = banco.MensagemDeMarketing(db, 4).Id;
        await db.SaveChangesAsync();

        await new RadarNoReplyJob(db, s.Uow, NullLogger<RadarNoReplyJob>.Instance, s.Relogio)
            .RunAsync(banco.TenantId, RadarBanco.AgoraUtc, default);

        Assert.Equal(0, s.Despachante.Quantos(RadarEventKeys.NoReply));
    }

    [Fact]
    public async Task Tentativa_de_contato_registrada_dispensa_o_aviso()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = OsEmContato(banco, db, 1303, horasAtras: 90);
        var sugestao = banco.Sugestao(db, status: RadarSuggestionStatus.Matched);
        sugestao.DecidedAt = RadarBanco.AgoraUtc.AddHours(-90);
        sugestao.ServiceOrderId = os.Id;
        sugestao.OutboxMessageId = banco.MensagemDeMarketing(db, 4).Id;
        db.ContactAttempts.Add(new ContactAttempt
        {
            TenantId = banco.TenantId,
            ServiceOrderId = os.Id,
            Channel = ContactChannel.Phone,
            Result = ContactResult.NoAnswer,
            ActorName = "Ana",
        });
        await db.SaveChangesAsync();

        await new RadarNoReplyJob(db, s.Uow, NullLogger<RadarNoReplyJob>.Instance, s.Relogio)
            .RunAsync(banco.TenantId, RadarBanco.AgoraUtc, default);

        Assert.Equal(0, s.Despachante.Quantos(RadarEventKeys.NoReply));
    }

    [Fact]
    public async Task Antes_das_72h_nao_avisa()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = OsEmContato(banco, db, 1304, horasAtras: 20);
        var sugestao = banco.Sugestao(db, status: RadarSuggestionStatus.Matched);
        sugestao.DecidedAt = RadarBanco.AgoraUtc.AddHours(-20);
        sugestao.ServiceOrderId = os.Id;
        sugestao.OutboxMessageId = banco.MensagemDeMarketing(db, 1).Id;
        await db.SaveChangesAsync();

        await new RadarNoReplyJob(db, s.Uow, NullLogger<RadarNoReplyJob>.Instance, s.Relogio)
            .RunAsync(banco.TenantId, RadarBanco.AgoraUtc, default);

        Assert.Equal(0, s.Despachante.Quantos(RadarEventKeys.NoReply));
    }

    [Fact]
    public async Task Match_sem_mensagem_enviada_nao_entra_no_aviso_de_sem_resposta()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        // "Registrar contato": não houve WhatsApp, então não há resposta a esperar.
        var os = OsEmContato(banco, db, 1305, horasAtras: 100);
        var sugestao = banco.Sugestao(db, status: RadarSuggestionStatus.Matched, enviavel: false);
        sugestao.DecidedAt = RadarBanco.AgoraUtc.AddHours(-100);
        sugestao.ServiceOrderId = os.Id;
        await db.SaveChangesAsync();

        await new RadarNoReplyJob(db, s.Uow, NullLogger<RadarNoReplyJob>.Instance, s.Relogio)
            .RunAsync(banco.TenantId, RadarBanco.AgoraUtc, default);

        Assert.Equal(0, s.Despachante.Quantos(RadarEventKeys.NoReply));
    }

    // ───────────────────────── Cancelamento automático ─────────────────────────

    [Fact]
    public async Task Os_do_radar_parada_em_contato_e_cancelada_com_motivo_sem_retorno()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = OsEmContato(banco, db, 1306, horasAtras: 24 * 40);
        await db.SaveChangesAsync();

        var job = new RadarAutoCancelJob(db, s.Os, NullLogger<RadarAutoCancelJob>.Instance, s.Relogio);
        Assert.Equal("radar.auto_cancel", job.Key);

        await job.RunAsync(banco.TenantId, RadarBanco.AgoraUtc, default);

        var recarregada = await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Id == os.Id);
        Assert.Equal(ServiceOrderStatus.Cancelled, recarregada.Status);
        Assert.Equal(RadarAutoCancelJob.MotivoSemRetorno, recarregada.CancelReason);
    }

    [Fact]
    public async Task Os_dentro_do_prazo_nao_e_cancelada()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = OsEmContato(banco, db, 1307, horasAtras: 24 * 5);
        await db.SaveChangesAsync();

        await new RadarAutoCancelJob(db, s.Os, NullLogger<RadarAutoCancelJob>.Instance, s.Relogio)
            .RunAsync(banco.TenantId, RadarBanco.AgoraUtc, default);

        var recarregada = await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Id == os.Id);
        Assert.Equal(ServiceOrderStatus.Contact, recarregada.Status);
    }

    [Fact]
    public async Task Os_de_outra_origem_nao_e_cancelada_pelo_radar()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = OsEmContato(banco, db, 1308, horasAtras: 24 * 60);
        os.Origin = ServiceOrderOrigin.WalkIn;
        await db.SaveChangesAsync();

        await new RadarAutoCancelJob(db, s.Os, NullLogger<RadarAutoCancelJob>.Instance, s.Relogio)
            .RunAsync(banco.TenantId, RadarBanco.AgoraUtc, default);

        var recarregada = await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Id == os.Id);
        Assert.Equal(ServiceOrderStatus.Contact, recarregada.Status);
    }

    [Fact]
    public async Task Cancelamento_automatico_desligado_com_zero_dias()
    {
        using var banco = new RadarBanco(ajustarSettings: s => s.RadarContactAutoCancelDays = 0);
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var os = OsEmContato(banco, db, 1309, horasAtras: 24 * 90);
        await db.SaveChangesAsync();

        await new RadarAutoCancelJob(db, s.Os, NullLogger<RadarAutoCancelJob>.Instance, s.Relogio)
            .RunAsync(banco.TenantId, RadarBanco.AgoraUtc, default);

        var recarregada = await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Id == os.Id);
        Assert.Equal(ServiceOrderStatus.Contact, recarregada.Status);
    }

    private static ServiceOrder OsEmContato(RadarBanco banco, Microsoft.EntityFrameworkCore.DbContext db, int numero,
        double horasAtras, UserRole fila = UserRole.Receptionist, Guid? responsavel = null)
    {
        var os = new ServiceOrder
        {
            TenantId = banco.TenantId,
            Number = numero,
            CustomerId = banco.ClienteId,
            VehicleId = banco.VeiculoId,
            Status = ServiceOrderStatus.Contact,
            Origin = ServiceOrderOrigin.Radar,
            QueueRole = fila,
            AssignedAgentId = responsavel,
            CustomerComplaint = "Civic 2008 de Sidney: hora do óleo",
            CreatedAt = RadarBanco.AgoraUtc.AddHours(-horasAtras),
        };
        db.Add(os);
        return os;
    }
}
