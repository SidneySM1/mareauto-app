using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Workers;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Mensagens;

/// <summary>
/// Regras de envio do <c>OutboxWorker</c> (MSG-06; NOTIFICACOES §8): retry em 1/5/30 min, 4xx sem
/// retry, 429 com retry, 3ª falha vira <c>Failed</c>, e a reserva da linha (duas instâncias não
/// pegam a mesma).
/// </summary>
public sealed class OutboxWorkerTests : MensagensTestBase
{
    private static OutboxMessage ComTentativas(int tentativas) => new()
    {
        TenantId = Guid.CreateVersion7(),
        Destination = "5585999990000",
        Body = "texto",
        EventKey = "service_order.ready",
        DedupeKey = "k",
        Status = OutboxStatus.Sending,
        Attempts = tentativas,
    };

    [Fact]
    public void Sucesso_grava_enviada_com_o_id_do_provedor()
    {
        var m = ComTentativas(1);

        OutboxWorker.Marcar(m, SendResult.Sucesso("uaz-123"));

        Assert.Equal(OutboxStatus.Sent, m.Status);
        Assert.Equal("uaz-123", m.ProviderMessageId);
        Assert.NotNull(m.SentAt);
        Assert.Null(m.NextAttemptAt);
        Assert.Null(m.LastError);
    }

    [Fact]
    public void Erro_4xx_que_nao_e_429_falha_na_hora_sem_retry()
    {
        var m = ComTentativas(1);

        OutboxWorker.Marcar(m, SendResult.Falha(400, "número inválido", retryable: false));

        Assert.Equal(OutboxStatus.Failed, m.Status);
        Assert.Null(m.NextAttemptAt);
        Assert.Equal("número inválido", m.LastError);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 5)]
    [InlineData(3, 30)]
    public void Falha_recuperavel_marca_retry_em_1_5_e_30_minutos(int tentativas, int minutosEsperados)
    {
        var m = ComTentativas(tentativas);
        var antes = DateTime.UtcNow;

        OutboxWorker.Marcar(m, SendResult.Falha(429, "limite do provedor", retryable: true));

        Assert.Equal(OutboxStatus.Retry, m.Status);
        Assert.NotNull(m.NextAttemptAt);
        var atraso = m.NextAttemptAt!.Value - antes;
        Assert.InRange(atraso.TotalMinutes, minutosEsperados - 0.1, minutosEsperados + 0.5);
    }

    [Fact]
    public void Ultima_falha_recuperavel_vira_failed()
    {
        var m = ComTentativas(OutboxMessage.MaxTentativas);

        OutboxWorker.Marcar(m, SendResult.Falha(500, "erro no provedor", retryable: true));

        Assert.Equal(OutboxStatus.Failed, m.Status);
        Assert.Null(m.NextAttemptAt);
    }

    [Fact]
    public void Os_atrasos_de_retry_sao_1_5_e_30_minutos()
    {
        Assert.Equal(
            [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30)],
            OutboxMessage.AtrasosDeRetry);
    }

    [Fact]
    public async Task Duas_instancias_nao_pegam_a_mesma_linha()
    {
        await using var db = NovoDb();
        var mensagem = NovaMensagem("service_order.ready", "5585999990000");
        db.OutboxMessages.Add(mensagem);
        await db.SaveChangesAsync();

        // Duas "instâncias" lendo o mesmo banco: só a primeira reserva.
        await using var dbA = NovoDb();
        await using var dbB = NovoDb();

        var primeira = await OutboxWorker.ReservarAsync(dbA, mensagem.Id, default);
        var segunda = await OutboxWorker.ReservarAsync(dbB, mensagem.Id, default);

        Assert.True(primeira);
        Assert.False(segunda);

        await using var leitura = NovoDb();
        var recarregada = await leitura.OutboxMessages.IgnoreQueryFilters().FirstAsync(m => m.Id == mensagem.Id);
        Assert.Equal(OutboxStatus.Sending, recarregada.Status);
        Assert.Equal(1, recarregada.Attempts);
    }

    [Fact]
    public void Teto_e_pausa_seguem_o_documento()
    {
        Assert.Equal(20, OutboxWorker.MaxPorMinuto);
        Assert.Equal(TimeSpan.FromSeconds(2), OutboxWorker.PausaMinima);
        Assert.Equal(TimeSpan.FromSeconds(4), OutboxWorker.PausaMaxima);
        Assert.Equal(TimeSpan.FromMinutes(30), OutboxWorker.ToleranciaDeSessaoFora);
    }
}
