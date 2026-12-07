using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Services.Quotes;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Orcamento;

/// <summary>
/// A estimativa sem o carro e a sua conversão (ORC-05; RN-19; T09). O que importa aqui: a
/// pré-aprovação NÃO muda o status da OS, e o "Confirmar orçamento" na entrada leva a OS de
/// <c>CheckedIn</c> direto a <c>Approved</c> — a única transição da tabela cujo ator é o sistema.
/// </summary>
public class EstimateServiceTests
{
    /// <summary>OS em <c>Contact</c> com estimativa enviada e pré-aprovada pelo cliente.</summary>
    private static async Task<Guid> OsComEstimativaPreAprovadaAsync(OrcamentoBanco banco, OrcamentoBanco.Servicos s)
    {
        var os = await banco.CriarOsAsync(s, ServiceOrderStatus.Contact);

        await s.Quotes.CriarAsync(new QuoteService.CriarOrcamento(banco.TenantId, os.Id, Estimativa: true), default);
        var itens = await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);
        await s.Quotes.EnviarAsync(banco.TenantId, os.Id,
            new QuoteService.PedidoDeEnvio(Papel: UserRole.Receptionist, AtorId: banco.RecepcaoId), default);

        // A pré-aprovação da estimativa é registrada pela Recepção: o cliente disse "pode fazer" por
        // telefone e assina na tela quando o carro chega. (`ManualEvidence` exigiria o print anexado.)
        var decisao = await s.Aprovacao.DecidirAsync(new QuoteApprovalService.PedidoDeDecisao(
            banco.TenantId, os.Id, [new QuoteApprovalService.Decisao(itens.Itens[0].Id, ApprovalStatus.Approved)],
            "Sidney Mota", DecisionChannel.Phone, AcceptanceMethod.ScreenSignature,
            AssinaturaBase64: OrcamentoBanco.AssinaturaFake,
            Papel: UserRole.Receptionist, AtorId: banco.RecepcaoId), default);

        Assert.True(decisao.Ok, decisao.Erro?.Mensagem);
        // RN-19: a pré-aprovação não mexe no status da OS.
        Assert.Equal(ServiceOrderStatus.Contact, decisao.Os!.Status);
        Assert.Null(decisao.Transicao);

        s.Despachante.Eventos.Clear();
        return os.Id;
    }

    [Fact]
    public async Task PreAprovacaoDaEstimativaNaoMudaOStatus()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var osId = await OsComEstimativaPreAprovadaAsync(banco, s);

        var os = await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Id == osId);
        Assert.Equal(ServiceOrderStatus.Contact, os.Status);
        Assert.True(await s.Estimativas.TemEstimativaPreAprovadaAsync(banco.TenantId, osId, default));
    }

    [Fact]
    public async Task ConfirmarEstimativaAplicaT09EPublicaQuoteApproved()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var osId = await OsComEstimativaPreAprovadaAsync(banco, s);

        // O carro chega: a OS vai a CheckedIn (T05) e a Recepção confirma o orçamento.
        var os = await db.ServiceOrders.FirstAsync(o => o.Id == osId);
        os.Status = ServiceOrderStatus.CheckedIn;
        os.CheckInIncomplete = false;
        await db.SaveChangesAsync();

        var r = await s.Estimativas.ConfirmarAsync(banco.TenantId, osId, banco.RecepcaoId, "Recepção", null, default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        Assert.Equal("T09", r.Transicao);
        Assert.Equal(ServiceOrderStatus.Approved, r.Os!.Status);
        Assert.False(r.Quote!.IsEstimate);
        Assert.Equal(QuoteStatus.Approved, r.Quote.Status);
        Assert.NotNull(r.Quote.SentAt);
        Assert.NotNull(r.Quote.DecidedAt);
        // O canal da PRÉ-aprovação é preservado (RN-19).
        Assert.Equal(DecisionChannel.Phone, r.Quote.DecisionChannel);
        Assert.Equal(189.90m, r.TotalAprovado);
        Assert.Contains(QuoteEventKeys.Approved, s.Despachante.Chaves);
    }

    [Fact]
    public async Task ConfirmarSemPreAprovacaoEhRecusado()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s, ServiceOrderStatus.Contact);

        await s.Quotes.CriarAsync(new QuoteService.CriarOrcamento(banco.TenantId, os.Id, Estimativa: true), default);
        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);

        var osAtual = await db.ServiceOrders.FirstAsync(o => o.Id == os.Id);
        osAtual.Status = ServiceOrderStatus.CheckedIn;
        await db.SaveChangesAsync();

        var r = await s.Estimativas.ConfirmarAsync(banco.TenantId, os.Id, banco.RecepcaoId, "Recepção", null, default);

        Assert.False(r.Ok);
        Assert.Equal(CodigosDeOrcamento.OrcamentoVazio, r.Erro!.Code);
    }

    [Fact]
    public async Task ConfirmarOrcamentoQueNaoEhEstimativaEhRecusado()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);

        var r = await s.Estimativas.ConfirmarAsync(banco.TenantId, os.Id, banco.RecepcaoId, "Recepção", null, default);

        Assert.False(r.Ok);
        Assert.Equal(CodigosDeOrcamento.OperacaoInvalida, r.Erro!.Code);
    }

    [Fact]
    public async Task SemEstimativaOTemEstimativaEhFalso()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        Assert.False(await s.Estimativas.TemEstimativaPreAprovadaAsync(banco.TenantId, os.Id, default));
    }
}
