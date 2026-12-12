using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Services.Quotes;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Orcamento;

/// <summary>
/// A decisão do cliente (ORC-03; T15; RN-16, RN-17): aprovação total, parcial, recusa total com
/// motivo, confirmação obrigatória na recusa de item de segurança, prova do aceite com IP e hash, e
/// a decisão de round, que NÃO é transição.
/// </summary>
public class QuoteApprovalTests
{
    /// <summary>OS com orçamento enviado e dois itens (um de segurança, um opcional).</summary>
    private static async Task<(ServiceOrder Os, Guid Seguranca, Guid Opcional)> OsComOrcamentoEnviadoAsync(
        OrcamentoBanco banco, OrcamentoBanco.Servicos s)
    {
        var os = await banco.CriarOsAsync(s);

        var seguranca = await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId, Urgencia: Urgency.Safety,
                Explicacao: "Pastilha com 2 mm"), banco.RecepcaoId, "Recepção", null, default);

        var opcional = await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(Descricao: "Higienização do ar-condicionado", PrecoUnitario: 199.90m,
                Urgencia: Urgency.Optional), banco.RecepcaoId, "Recepção", null, default);

        var envio = await s.Quotes.EnviarAsync(banco.TenantId, os.Id,
            new QuoteService.PedidoDeEnvio(Papel: UserRole.Receptionist, AtorId: banco.RecepcaoId), default);
        Assert.True(envio.Ok, envio.Erro?.Mensagem);

        s.Despachante.Eventos.Clear();
        return (os, seguranca.Itens[0].Id, opcional.Itens[0].Id);
    }

    [Fact]
    public async Task AprovacaoTotalPeloLinkAplicaT15EPublicaQuoteApproved()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var (os, seguranca, opcional) = await OsComOrcamentoEnviadoAsync(banco, s);

        var r = await s.Aprovacao.DecidirAsync(new QuoteApprovalService.PedidoDeDecisao(
            banco.TenantId, os.Id,
            [new QuoteApprovalService.Decisao(seguranca, ApprovalStatus.Approved),
             new QuoteApprovalService.Decisao(opcional, ApprovalStatus.Approved)],
            "Sidney Mota", DecisionChannel.PublicLink, AcceptanceMethod.PublicLink,
            Ip: "191.10.20.30", UserAgent: "Android"), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        Assert.Equal(QuoteStatus.Approved, r.Resultado);
        Assert.Equal("T15", r.Transicao);
        Assert.Equal(ServiceOrderStatus.Approved, r.Os!.Status);
        Assert.Equal(389.80m, r.TotalAprovado);
        Assert.Contains(QuoteEventKeys.Approved, s.Despachante.Chaves);

        // Os totais da OS seguem o orçamento aprovado (RN-12).
        var osAtual = await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Id == os.Id);
        Assert.Equal(389.80m, osAtual.Total);
        Assert.False(osAtual.HasPendingQuote);
    }

    [Fact]
    public async Task AprovacaoPeloLinkGuardaIpUserAgentEHash()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var (os, seguranca, opcional) = await OsComOrcamentoEnviadoAsync(banco, s);

        var r = await s.Aprovacao.DecidirAsync(new QuoteApprovalService.PedidoDeDecisao(
            banco.TenantId, os.Id,
            [new QuoteApprovalService.Decisao(seguranca, ApprovalStatus.Approved),
             new QuoteApprovalService.Decisao(opcional, ApprovalStatus.Approved)],
            "Sidney Mota", DecisionChannel.PublicLink, AcceptanceMethod.PublicLink,
            Ip: "191.10.20.30", UserAgent: "Mozilla/5.0 (Android)"), default);

        var aceite = r.Aceite!;
        Assert.Equal(AcceptanceKind.QuoteApproval, aceite.Kind);
        Assert.Equal(AcceptanceMethod.PublicLink, aceite.Method);
        Assert.Equal("Sidney Mota", aceite.SignerName);
        Assert.Equal("191.10.20.30", aceite.Ip);
        Assert.Equal("Mozilla/5.0 (Android)", aceite.UserAgent);
        Assert.Equal(64, aceite.DocumentHash.Length);
        Assert.Equal(QuoteApprovalService.TextoDeConsentimento, aceite.TermTextSnapshot);
        Assert.Equal(r.Quote!.Id, aceite.QuoteId);
        Assert.Equal(aceite.Id, r.Quote.AcceptanceRecordId);
    }

    [Fact]
    public async Task AprovacaoParcialMarcaPartiallyApprovedEVaiParaApproved()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var (os, seguranca, opcional) = await OsComOrcamentoEnviadoAsync(banco, s);

        var r = await s.Aprovacao.DecidirAsync(new QuoteApprovalService.PedidoDeDecisao(
            banco.TenantId, os.Id,
            [new QuoteApprovalService.Decisao(seguranca, ApprovalStatus.Approved),
             new QuoteApprovalService.Decisao(opcional, ApprovalStatus.Deferred)],
            "Sidney Mota", DecisionChannel.PublicLink, AcceptanceMethod.PublicLink), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        Assert.Equal(QuoteStatus.PartiallyApproved, r.Resultado);
        Assert.Equal(ServiceOrderStatus.Approved, r.Os!.Status);
        Assert.Equal(189.90m, r.TotalAprovado);
        Assert.Contains(QuoteEventKeys.PartiallyApproved, s.Despachante.Chaves);
    }

    // ── RN-17: item de segurança ──

    [Fact]
    public async Task RecusarItemDeSegurancaSemConfirmarEhBloqueado()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var (os, seguranca, opcional) = await OsComOrcamentoEnviadoAsync(banco, s);

        var r = await s.Aprovacao.DecidirAsync(new QuoteApprovalService.PedidoDeDecisao(
            banco.TenantId, os.Id,
            [new QuoteApprovalService.Decisao(seguranca, ApprovalStatus.Rejected),
             new QuoteApprovalService.Decisao(opcional, ApprovalStatus.Approved)],
            "Sidney Mota", DecisionChannel.PublicLink, AcceptanceMethod.PublicLink), default);

        Assert.False(r.Ok);
        Assert.Equal(CodigosDeOrcamento.Validacao, r.Erro!.Code);
        Assert.Contains("segurança", r.Erro.Mensagem);

        // Nada foi gravado: o item segue pendente.
        var item = await db.QuoteItems.AsNoTracking().FirstAsync(i => i.Id == seguranca);
        Assert.Equal(ApprovalStatus.Pending, item.ApprovalStatus);
    }

    [Fact]
    public async Task RecusarItemDeSegurancaConfirmadoRegistraAConfirmacao()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var (os, seguranca, opcional) = await OsComOrcamentoEnviadoAsync(banco, s);

        var r = await s.Aprovacao.DecidirAsync(new QuoteApprovalService.PedidoDeDecisao(
            banco.TenantId, os.Id,
            [new QuoteApprovalService.Decisao(seguranca, ApprovalStatus.Rejected, ConfirmacaoSeguranca: true),
             new QuoteApprovalService.Decisao(opcional, ApprovalStatus.Approved)],
            "Sidney Mota", DecisionChannel.PublicLink, AcceptanceMethod.PublicLink), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        Assert.Equal(QuoteStatus.PartiallyApproved, r.Resultado);

        var item = await db.QuoteItems.AsNoTracking().FirstAsync(i => i.Id == seguranca);
        Assert.Equal(ApprovalStatus.Rejected, item.ApprovalStatus);
        Assert.True(item.SafetyRejectionConfirmed);
    }

    // ── recusa total ──

    [Fact]
    public async Task RecusaTotalExigeMotivo()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var (os, seguranca, opcional) = await OsComOrcamentoEnviadoAsync(banco, s);

        var r = await s.Aprovacao.DecidirAsync(new QuoteApprovalService.PedidoDeDecisao(
            banco.TenantId, os.Id,
            [new QuoteApprovalService.Decisao(seguranca, ApprovalStatus.Rejected, true),
             new QuoteApprovalService.Decisao(opcional, ApprovalStatus.Rejected)],
            "Sidney Mota", DecisionChannel.PublicLink, AcceptanceMethod.PublicLink), default);

        Assert.False(r.Ok);
        Assert.Equal(CodigosDeOrcamento.Validacao, r.Erro!.Code);
    }

    [Fact]
    public async Task RecusaTotalGravaMotivoENaoCancelaAOs()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var (os, seguranca, opcional) = await OsComOrcamentoEnviadoAsync(banco, s);

        var r = await s.Aprovacao.DecidirAsync(new QuoteApprovalService.PedidoDeDecisao(
            banco.TenantId, os.Id,
            [new QuoteApprovalService.Decisao(seguranca, ApprovalStatus.Rejected, true),
             new QuoteApprovalService.Decisao(opcional, ApprovalStatus.Rejected)],
            "Sidney Mota", DecisionChannel.PublicLink, AcceptanceMethod.PublicLink,
            MotivoRecusa: QuoteRejectionReason.TooExpensive, ObservacaoRecusa: "Vou ver com meu mecânico"), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        Assert.Equal(QuoteStatus.Rejected, r.Resultado);
        Assert.Equal(QuoteRejectionReason.TooExpensive, r.Quote!.RejectionReason);
        Assert.Equal("Vou ver com meu mecânico", r.Quote.RejectionNote);
        Assert.Null(r.Transicao);
        // O carro pode estar no pátio: a OS fica em QuoteSent até a equipe liberar (T17) ou cancelar (T18).
        Assert.Equal(ServiceOrderStatus.QuoteSent, r.Os!.Status);
        Assert.Contains(QuoteEventKeys.Rejected, s.Despachante.Chaves);
        Assert.Equal(0m, r.TotalAprovado);
    }

    [Fact]
    public async Task MotivoDaRecusaViraTextoNoEvento()
    {
        Assert.Equal("achei caro", QuoteApprovalService.MotivoEmPortugues(QuoteRejectionReason.TooExpensive, null));
        Assert.Equal("vou pensar — ligo amanhã",
            QuoteApprovalService.MotivoEmPortugues(QuoteRejectionReason.WillThink, "ligo amanhã"));
        Assert.Null(QuoteApprovalService.MotivoEmPortugues(null, null));
    }

    // ── já respondido / expirado ──

    [Fact]
    public async Task OrcamentoJaRespondidoRecusaNovaDecisao()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var (os, seguranca, opcional) = await OsComOrcamentoEnviadoAsync(banco, s);

        var decisoes = new List<QuoteApprovalService.Decisao>
        {
            new(seguranca, ApprovalStatus.Approved),
            new(opcional, ApprovalStatus.Approved),
        };

        await s.Aprovacao.DecidirAsync(new QuoteApprovalService.PedidoDeDecisao(
            banco.TenantId, os.Id, decisoes, "Sidney", DecisionChannel.PublicLink, AcceptanceMethod.PublicLink), default);

        var segunda = await s.Aprovacao.DecidirAsync(new QuoteApprovalService.PedidoDeDecisao(
            banco.TenantId, os.Id, decisoes, "Sidney", DecisionChannel.PublicLink, AcceptanceMethod.PublicLink), default);

        Assert.False(segunda.Ok);
        Assert.Equal(CodigosDeOrcamento.OrcamentoJaRespondido, segunda.Erro!.Code);
    }

    [Fact]
    public async Task OrcamentoExpiradoNaoAceitaDecisao()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var (os, seguranca, _) = await OsComOrcamentoEnviadoAsync(banco, s);

        var quote = await s.Quotes.VigenteAsync(banco.TenantId, os.Id, default);
        quote!.Status = QuoteStatus.Expired;
        await db.SaveChangesAsync();

        var r = await s.Aprovacao.DecidirAsync(new QuoteApprovalService.PedidoDeDecisao(
            banco.TenantId, os.Id, [new QuoteApprovalService.Decisao(seguranca, ApprovalStatus.Approved)],
            "Sidney", DecisionChannel.PublicLink, AcceptanceMethod.PublicLink), default);

        Assert.False(r.Ok);
        Assert.Equal(CodigosDeOrcamento.OrcamentoExpirado, r.Erro!.Code);
    }

    [Fact]
    public async Task SemAceiteDoTermoNaoDecide()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var (os, seguranca, _) = await OsComOrcamentoEnviadoAsync(banco, s);

        var r = await s.Aprovacao.DecidirAsync(new QuoteApprovalService.PedidoDeDecisao(
            banco.TenantId, os.Id, [new QuoteApprovalService.Decisao(seguranca, ApprovalStatus.Approved)],
            "Sidney", DecisionChannel.PublicLink, AcceptanceMethod.PublicLink, AceiteTermo: false), default);

        Assert.False(r.Ok);
        Assert.Equal(CodigosDeOrcamento.AceiteIncompleto, r.Erro!.Code);
    }

    [Fact]
    public async Task SemNomeNaoDecide()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var (os, seguranca, _) = await OsComOrcamentoEnviadoAsync(banco, s);

        var r = await s.Aprovacao.DecidirAsync(new QuoteApprovalService.PedidoDeDecisao(
            banco.TenantId, os.Id, [new QuoteApprovalService.Decisao(seguranca, ApprovalStatus.Approved)],
            "  ", DecisionChannel.PublicLink, AcceptanceMethod.PublicLink), default);

        Assert.False(r.Ok);
        Assert.Equal(CodigosDeOrcamento.Validacao, r.Erro!.Code);
    }

    // ── balcão e registro manual ──

    [Fact]
    public async Task AprovacaoNoBalcaoExigeAssinatura()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var (os, seguranca, opcional) = await OsComOrcamentoEnviadoAsync(banco, s);

        var semTraco = await s.Aprovacao.DecidirAsync(new QuoteApprovalService.PedidoDeDecisao(
            banco.TenantId, os.Id,
            [new QuoteApprovalService.Decisao(seguranca, ApprovalStatus.Approved),
             new QuoteApprovalService.Decisao(opcional, ApprovalStatus.Approved)],
            "Sidney Mota", DecisionChannel.Counter, AcceptanceMethod.ScreenSignature,
            Papel: UserRole.Receptionist, AtorId: banco.RecepcaoId, AtorNome: "Recepção"), default);

        Assert.False(semTraco.Ok);
        Assert.Equal(CodigosDeOrcamento.AceiteIncompleto, semTraco.Erro!.Code);

        var comAssinatura = await s.Aprovacao.DecidirAsync(new QuoteApprovalService.PedidoDeDecisao(
            banco.TenantId, os.Id,
            [new QuoteApprovalService.Decisao(seguranca, ApprovalStatus.Approved),
             new QuoteApprovalService.Decisao(opcional, ApprovalStatus.Approved)],
            "Sidney Mota", DecisionChannel.Counter, AcceptanceMethod.ScreenSignature,
            AssinaturaBase64: OrcamentoBanco.AssinaturaFake,
            Papel: UserRole.Receptionist, AtorId: banco.RecepcaoId, AtorNome: "Recepção"), default);

        Assert.True(comAssinatura.Ok, comAssinatura.Erro?.Mensagem);
        Assert.Equal(DecisionChannel.Counter, comAssinatura.Quote!.DecisionChannel);
        Assert.NotNull(comAssinatura.Aceite!.SignatureAttachmentId);
        // Conta SÓ assinatura: o envio do orçamento também guarda um arquivo agora (o PDF de
        // ORC-13), e contar tudo faria este teste falhar por motivo que não é o dele.
        Assert.Equal(1, banco.Storage.QuantidadeCom("os-assinaturas"));
    }

    [Fact]
    public async Task RegistroManualGuardaCanalEEvidencia()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var (os, seguranca, opcional) = await OsComOrcamentoEnviadoAsync(banco, s);

        var r = await s.Aprovacao.DecidirAsync(new QuoteApprovalService.PedidoDeDecisao(
            banco.TenantId, os.Id,
            [new QuoteApprovalService.Decisao(seguranca, ApprovalStatus.Approved),
             new QuoteApprovalService.Decisao(opcional, ApprovalStatus.Approved)],
            "Sidney Mota", DecisionChannel.WhatsApp, AcceptanceMethod.ScreenSignature,
            AssinaturaBase64: OrcamentoBanco.AssinaturaFake,
            Papel: UserRole.Receptionist, AtorId: banco.RecepcaoId, AtorNome: "Recepção Teste"), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        Assert.Equal(DecisionChannel.WhatsApp, r.Aceite!.DecisionChannel);
        Assert.Equal("T15", r.Transicao);
    }

    // ── RN-14: decisão de round não é transição ──

    [Fact]
    public async Task DecisaoDeRoundNaoMudaStatusEZeraPendencia()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var (os, seguranca, opcional) = await OsComOrcamentoEnviadoAsync(banco, s);

        await s.Aprovacao.DecidirAsync(new QuoteApprovalService.PedidoDeDecisao(
            banco.TenantId, os.Id,
            [new QuoteApprovalService.Decisao(seguranca, ApprovalStatus.Approved),
             new QuoteApprovalService.Decisao(opcional, ApprovalStatus.Approved)],
            "Sidney", DecisionChannel.PublicLink, AcceptanceMethod.PublicLink), default);

        // A OS entra em execução e o mecânico encontra um serviço novo (RN-14).
        var osAtual = await db.ServiceOrders.FirstAsync(o => o.Id == os.Id);
        osAtual.Status = ServiceOrderStatus.InProgress;
        await db.SaveChangesAsync();

        var extra = await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(Descricao: "Fluido de freio", PrecoUnitario: 149.90m),
            banco.MecanicoId, "Mecânico", null, default);
        await s.Quotes.EnviarRoundAsync(banco.TenantId, os.Id,
            new QuoteService.PedidoDeEnvio(AtorId: banco.RecepcaoId), default);
        s.Despachante.Eventos.Clear();

        var r = await s.Aprovacao.DecidirAsync(new QuoteApprovalService.PedidoDeDecisao(
            banco.TenantId, os.Id, [new QuoteApprovalService.Decisao(extra.Itens[0].Id, ApprovalStatus.Approved)],
            "Sidney", DecisionChannel.PublicLink, AcceptanceMethod.PublicLink), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        Assert.Null(r.Transicao);
        Assert.Equal(ServiceOrderStatus.InProgress, r.Os!.Status);
        Assert.Equal(QuoteStatus.Approved, r.Resultado);
        Assert.Equal(539.70m, r.TotalAprovado);

        var depois = await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Id == os.Id);
        Assert.False(depois.HasPendingQuote);
    }

    [Fact]
    public async Task PedirAtualizacaoAvisaARecepcao()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var (os, _, _) = await OsComOrcamentoEnviadoAsync(banco, s);

        var (ok, erro) = await s.Aprovacao.PedirAtualizacaoAsync(banco.TenantId, os.Id, "191.1.2.3", default);

        Assert.True(ok);
        Assert.Null(erro);
        Assert.Contains(QuoteEventKeys.UpdateRequested, s.Despachante.Chaves);
        Assert.True(s.Despachante.Ultimo(QuoteEventKeys.UpdateRequested)!.IsReactive);
    }

    [Fact]
    public async Task TokenPublicoResolveAOsEMudaComARotacao()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var (os, _, _) = await OsComOrcamentoEnviadoAsync(banco, s);

        var token = s.Links.Token(os);
        Assert.NotNull(await s.Aprovacao.PorTokenAsync(token, default));

        // Rotacionar o link (FUN-11) derruba o token antigo.
        var osAtual = await db.ServiceOrders.FirstAsync(o => o.Id == os.Id);
        osAtual.PublicTokenVersion++;
        await db.SaveChangesAsync();

        Assert.Null(await s.Aprovacao.PorTokenAsync(token, default));
        Assert.Null(await s.Aprovacao.PorTokenAsync("token-invalido", default));
    }
}
