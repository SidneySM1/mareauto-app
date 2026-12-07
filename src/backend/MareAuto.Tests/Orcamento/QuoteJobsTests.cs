using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Services.Quotes;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Orcamento;

/// <summary>
/// Os dois jobs do módulo (ORC-04; RN-18): expiração da validade e lembrete de orçamento sem
/// resposta. Os dois rodam a cada tick do <c>SchedulerWorker</c>, então o que se testa aqui é tanto
/// o efeito quanto a IDEMPOTÊNCIA — rodar de novo não pode mandar a mesma mensagem duas vezes.
/// </summary>
public class QuoteJobsTests
{
    /// <summary>OS com orçamento enviado há <paramref name="horasAtras"/> horas.</summary>
    private static async Task<Guid> OsComOrcamentoEnviadoAsync(OrcamentoBanco banco, OrcamentoBanco.Servicos s,
        int horasAtras, int? validadeDias = 7)
    {
        var os = await banco.CriarOsAsync(s);
        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);
        await s.Quotes.EnviarAsync(banco.TenantId, os.Id, new QuoteService.PedidoDeEnvio(
            ValidadeDias: validadeDias, Papel: UserRole.Receptionist, AtorId: banco.RecepcaoId), default);

        var quote = await s.Quotes.VigenteAsync(banco.TenantId, os.Id, default);
        quote!.SentAt = DateTime.UtcNow.AddHours(-horasAtras);
        quote.ValidUntil = quote.SentAt.Value.AddDays(validadeDias ?? 7);
        await s.Db.SaveChangesAsync();

        s.Despachante.Eventos.Clear();
        return os.Id;
    }

    // ── RN-18: expiração ──

    [Fact]
    public async Task OrcamentoVencidoViraExpiredEAvisaAEquipe()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var osId = await OsComOrcamentoEnviadoAsync(banco, s, horasAtras: 24 * 10);

        await s.Expiracao.RunAsync(banco.TenantId, DateTime.Now, default);

        var quote = await db.Quotes.AsNoTracking().FirstAsync(q => q.ServiceOrderId == osId);
        Assert.Equal(QuoteStatus.Expired, quote.Status);
        Assert.Contains(QuoteEventKeys.Expired, s.Despachante.Chaves);

        // A OS NÃO é cancelada: a decisão (renovar, nova versão, liberar) é da equipe.
        var os = await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Id == osId);
        Assert.Equal(ServiceOrderStatus.QuoteSent, os.Status);
    }

    [Fact]
    public async Task ExpiracaoNaoRodaDuasVezesNoMesmoOrcamento()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        await OsComOrcamentoEnviadoAsync(banco, s, horasAtras: 24 * 10);

        await s.Expiracao.RunAsync(banco.TenantId, DateTime.Now, default);
        var depoisDoPrimeiro = s.Despachante.Chaves.Count(k => k == QuoteEventKeys.Expired);

        await s.Expiracao.RunAsync(banco.TenantId, DateTime.Now, default);
        var depoisDoSegundo = s.Despachante.Chaves.Count(k => k == QuoteEventKeys.Expired);

        Assert.Equal(1, depoisDoPrimeiro);
        Assert.Equal(1, depoisDoSegundo);
    }

    [Fact]
    public async Task OrcamentoDentroDaValidadeNaoExpira()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var osId = await OsComOrcamentoEnviadoAsync(banco, s, horasAtras: 2);

        await s.Expiracao.RunAsync(banco.TenantId, DateTime.Now, default);

        var quote = await db.Quotes.AsNoTracking().FirstAsync(q => q.ServiceOrderId == osId);
        Assert.Equal(QuoteStatus.Sent, quote.Status);
        Assert.DoesNotContain(QuoteEventKeys.Expired, s.Despachante.Chaves);
    }

    [Fact]
    public async Task OrcamentoDeOsFechadaExpiraSemAvisar()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var osId = await OsComOrcamentoEnviadoAsync(banco, s, horasAtras: 24 * 10);

        var os = await db.ServiceOrders.FirstAsync(o => o.Id == osId);
        os.Status = ServiceOrderStatus.Cancelled;
        os.CancelledAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        await s.Expiracao.RunAsync(banco.TenantId, DateTime.Now, default);

        var quote = await db.Quotes.AsNoTracking().FirstAsync(q => q.ServiceOrderId == osId);
        Assert.Equal(QuoteStatus.Expired, quote.Status);
        Assert.DoesNotContain(QuoteEventKeys.Expired, s.Despachante.Chaves);
    }

    // ── ORC-04: lembrete ──

    [Fact]
    public async Task LembreteSaiUmaVezDepoisDasHorasConfiguradas()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var osId = await OsComOrcamentoEnviadoAsync(banco, s, horasAtras: 30);

        await s.Lembrete.RunAsync(banco.TenantId, DateTime.Now, default);
        Assert.Equal(1, s.Despachante.Chaves.Count(k => k == QuoteEventKeys.Reminder));

        var quote = await db.Quotes.AsNoTracking().FirstAsync(q => q.ServiceOrderId == osId);
        Assert.NotNull(quote.ReminderSentAt);

        // Segunda passada: 1× por orçamento.
        await s.Lembrete.RunAsync(banco.TenantId, DateTime.Now, default);
        Assert.Equal(1, s.Despachante.Chaves.Count(k => k == QuoteEventKeys.Reminder));
    }

    [Fact]
    public async Task LembreteNaoSaiAntesDoPrazo()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        await OsComOrcamentoEnviadoAsync(banco, s, horasAtras: 2);

        await s.Lembrete.RunAsync(banco.TenantId, DateTime.Now, default);

        Assert.DoesNotContain(QuoteEventKeys.Reminder, s.Despachante.Chaves);
    }

    [Fact]
    public async Task LembreteDesligadoNaOficinaNaoDispara()
    {
        using var banco = new OrcamentoBanco(s => s.QuoteReminderHours = null);
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        await OsComOrcamentoEnviadoAsync(banco, s, horasAtras: 72);

        await s.Lembrete.RunAsync(banco.TenantId, DateTime.Now, default);

        Assert.DoesNotContain(QuoteEventKeys.Reminder, s.Despachante.Chaves);
    }

    [Fact]
    public async Task ClienteQueJaRespondeuNaoEhCobrado()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var osId = await OsComOrcamentoEnviadoAsync(banco, s, horasAtras: 30);

        var os = await db.ServiceOrders.FirstAsync(o => o.Id == osId);
        os.CustomerRepliedAt = DateTime.UtcNow.AddHours(-1);
        await db.SaveChangesAsync();

        await s.Lembrete.RunAsync(banco.TenantId, DateTime.Now, default);

        Assert.DoesNotContain(QuoteEventKeys.Reminder, s.Despachante.Chaves);
        // Mesmo sem mandar, o orçamento é marcado para o job não voltar nele toda hora.
        var quote = await db.Quotes.AsNoTracking().FirstAsync(q => q.ServiceOrderId == osId);
        Assert.NotNull(quote.ReminderSentAt);
    }

    [Fact]
    public async Task OrcamentoVencidoNaoRecebeLembrete()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var osId = await OsComOrcamentoEnviadoAsync(banco, s, horasAtras: 24 * 10);

        await s.Lembrete.RunAsync(banco.TenantId, DateTime.Now, default);

        Assert.DoesNotContain(QuoteEventKeys.Reminder, s.Despachante.Chaves);
    }

    [Fact]
    public void ChavesEIntervalosDosJobsSaoOsDocumentados()
    {
        using var banco = new OrcamentoBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        Assert.Equal("quote.expiration", s.Expiracao.Key);
        Assert.Equal(TimeSpan.FromHours(1), s.Expiracao.Interval);
        Assert.Equal("quote.reminder", s.Lembrete.Key);
        Assert.Equal(TimeSpan.FromMinutes(30), s.Lembrete.Interval);
    }

    [Fact]
    public void CatalogoDeEventosTemAsNoveChavesDeNotificacoes()
    {
        // NOTIFICACOES §3: nenhuma chave a mais, nenhuma a menos — a seed de `mensagens` tem uma
        // regra e um template para cada uma destas.
        Assert.Equal(9, QuoteEventKeys.Todos.Count);
        Assert.All(QuoteEventKeys.Todos, chave => Assert.StartsWith("quote.", chave));
        Assert.Contains("quote.sent", QuoteEventKeys.Todos);
        Assert.Contains("quote.reminder", QuoteEventKeys.Todos);
        Assert.Contains("quote.approved", QuoteEventKeys.Todos);
        Assert.Contains("quote.partially_approved", QuoteEventKeys.Todos);
        Assert.Contains("quote.rejected", QuoteEventKeys.Todos);
        Assert.Contains("quote.expired", QuoteEventKeys.Todos);
        Assert.Contains("quote.additional_pending", QuoteEventKeys.Todos);
        Assert.Contains("quote.additional_authorization", QuoteEventKeys.Todos);
        Assert.Contains("quote.update_requested", QuoteEventKeys.Todos);
    }
}
