using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Services.Quotes;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Orcamento;

/// <summary>
/// O editor do orçamento (ORC-01, ORC-02, ORC-06): itens de catálogo, kit, avulso e terceiro;
/// rounds de RN-14; nova versão de RN-15; limite de desconto de RN-13; e o envio T11, que precisa
/// passar pela máquina de estados de verdade.
/// </summary>
public class QuoteServiceTests
{
    [Fact]
    public async Task ItemDeCatalogoHerdaPrecoTempoEGarantia()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        var r = await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        var item = Assert.Single(r.Itens);
        Assert.Equal("Troca de pastilhas dianteiras", item.Description);
        Assert.Equal(189.90m, item.UnitPrice);
        Assert.Equal(60, item.EstimatedMinutes);
        Assert.Equal(90, item.WarrantyDays);
        Assert.Equal(QuoteItemType.Labor, item.Type);
        Assert.Equal(ApprovalStatus.Pending, item.ApprovalStatus);
        Assert.Equal(189.90m, r.Totais.MaoDeObra);
    }

    [Fact]
    public async Task ServicoPorHoraUsaValorHoraDaOficina()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        var r = await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoPorHoraId), banco.RecepcaoId, "Recepção", null, default);

        // RN-09: 120,00/h × 90 min = 180,00.
        Assert.Equal(180m, Assert.Single(r.Itens).UnitPrice);
    }

    [Fact]
    public async Task KitExplodeEmItensIndependentes()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        var r = await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(KitId: banco.KitId), banco.RecepcaoId, "Recepção", null, default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        Assert.Equal(2, r.Itens.Count);
        Assert.All(r.Itens, i => Assert.Equal(banco.KitId, i.KitId));
        Assert.All(r.Itens, i => Assert.Equal(QuoteItemSource.Kit, i.Source));
        Assert.Contains(r.Itens, i => i.Type == QuoteItemType.Labor);
        Assert.Contains(r.Itens, i => i.Type == QuoteItemType.Part);
    }

    [Fact]
    public async Task ItemAvulsoExigeDescricao()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        var r = await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(Descricao: null, PrecoUnitario: 180m), banco.RecepcaoId, "Recepção", null, default);

        Assert.False(r.Ok);
        Assert.Equal(CodigosDeOrcamento.Validacao, r.Erro!.Code);
    }

    [Fact]
    public async Task ItemAvulsoPodeIrParaOCatalogo()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        var r = await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(Descricao: "Limpeza de bicos", PrecoUnitario: 180m, Minutos: 60,
                SalvarNoCatalogo: true), banco.RecepcaoId, "Recepção", null, default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        var novo = await db.ServiceCatalogItems.FirstOrDefaultAsync(c => c.Name == "Limpeza de bicos");
        Assert.NotNull(novo);
        Assert.Equal(180m, novo!.Price);
        Assert.Equal(novo.Id, Assert.Single(r.Itens).ServiceCatalogItemId);
    }

    [Fact]
    public async Task TerceiroExigeCusto()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        var semCusto = await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(Tipo: QuoteItemType.ThirdParty, Descricao: "Retífica de cabeçote",
                PrecoUnitario: 1800m), banco.RecepcaoId, "Recepção", null, default);
        Assert.False(semCusto.Ok);
        Assert.Equal(CodigosDeOrcamento.Validacao, semCusto.Erro!.Code);

        var comCusto = await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(Tipo: QuoteItemType.ThirdParty, Descricao: "Retífica de cabeçote",
                PrecoUnitario: 1800m, Custo: 1200m, FornecedorId: banco.FornecedorId,
                PrevisaoRetorno: DateTime.UtcNow.AddDays(4)), banco.RecepcaoId, "Recepção", null, default);

        Assert.True(comCusto.Ok, comCusto.Erro?.Mensagem);
        var item = Assert.Single(comCusto.Itens);
        Assert.Equal(1200m, item.CostPrice);
        Assert.Equal(banco.FornecedorId, item.SupplierId);
        Assert.Equal(BlockReason.ThirdParty, item.BlockReason);
        Assert.Equal(1800m, comCusto.Totais.Terceiros);
    }

    [Fact]
    public async Task TerceiroRetornouFechaOItem()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        var criado = await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(Tipo: QuoteItemType.ThirdParty, Descricao: "Retífica", PrecoUnitario: 1800m,
                Custo: 1200m), banco.RecepcaoId, "Recepção", null, default);
        var itemId = criado.Itens[0].Id;

        var (item, erro) = await s.Quotes.TerceiroRetornouAsync(banco.TenantId, os.Id, itemId,
            banco.MecanicoId, "Mecânico", default);

        Assert.Null(erro);
        Assert.Equal(ExecutionStatus.Done, item!.ExecutionStatus);
        Assert.Null(item.BlockReason);
        Assert.NotNull(item.CompletedAt);
    }

    // ── RN-13: limite de desconto ──

    [Fact]
    public async Task DescontoAcimaDoLimiteSemPermissaoEhRecusado()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(Descricao: "Serviço", PrecoUnitario: 1000m), banco.RecepcaoId, "Recepção", null, default);

        var (_, _, totais, erro) = await s.Quotes.AplicarDescontoAsync(banco.TenantId, os.Id,
            percentual: true, valor: 15m, podeDescontoAcimaDoLimite: false,
            banco.RecepcaoId, "Recepção", null, default);

        Assert.NotNull(erro);
        Assert.Equal(CodigosDeOrcamento.DescontoRequerAprovacao, erro!.Code);
        Assert.Equal(15m, totais.PercentualDeDesconto);
    }

    [Fact]
    public async Task DescontoAcimaDoLimiteComPermissaoPassa()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(Descricao: "Serviço", PrecoUnitario: 1000m), banco.GerenteId, "Gerente", null, default);

        var (quote, linha, totais, erro) = await s.Quotes.AplicarDescontoAsync(banco.TenantId, os.Id,
            percentual: true, valor: 15m, podeDescontoAcimaDoLimite: true,
            banco.GerenteId, "Gerente", null, default);

        Assert.Null(erro);
        Assert.NotNull(linha);
        Assert.Equal(QuoteItemType.Discount, linha!.Type);
        Assert.Equal(150m, linha.UnitPrice);
        Assert.Equal(850m, quote!.Total);
        Assert.Equal(150m, totais.Desconto);
    }

    [Fact]
    public async Task DescontoZeroRemoveALinha()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(Descricao: "Serviço", PrecoUnitario: 1000m), banco.GerenteId, "Gerente", null, default);
        await s.Quotes.AplicarDescontoAsync(banco.TenantId, os.Id, true, 5m, true, banco.GerenteId, "Gerente", null, default);
        await s.Quotes.AplicarDescontoAsync(banco.TenantId, os.Id, true, 0m, true, banco.GerenteId, "Gerente", null, default);

        var quote = await s.Quotes.VigenteAsync(banco.TenantId, os.Id, default, rastrear: false);
        var itens = await s.Quotes.ItensAsync(banco.TenantId, quote!.Id, default, rastrear: false);
        Assert.DoesNotContain(itens, i => i.Type == QuoteItemType.Discount);
        Assert.Equal(1000m, quote.Total);
    }

    // ── T11: envio ──

    [Fact]
    public async Task OrcamentoVazioNaoPodeSerEnviado()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        await s.Quotes.CriarAsync(new QuoteService.CriarOrcamento(banco.TenantId, os.Id), default);

        var r = await s.Quotes.EnviarAsync(banco.TenantId, os.Id,
            new QuoteService.PedidoDeEnvio(Papel: UserRole.Receptionist, AtorId: banco.RecepcaoId), default);

        Assert.False(r.Ok);
        Assert.Equal(CodigosDeOrcamento.OrcamentoVazio, r.Erro!.Code);
    }

    [Fact]
    public async Task EnviarAplicaT11EPublicaQuoteSent()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);
        s.Despachante.Eventos.Clear();

        var r = await s.Quotes.EnviarAsync(banco.TenantId, os.Id, new QuoteService.PedidoDeEnvio(
            ValidadeDias: 7, Papel: UserRole.Receptionist, AtorId: banco.RecepcaoId, AtorNome: "Recepção"), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        Assert.Equal("T11", r.TransicaoAplicada);
        Assert.Equal(QuoteStatus.Sent, r.Quote!.Status);
        Assert.Equal(ServiceOrderStatus.QuoteSent, r.Os!.Status);
        Assert.NotNull(r.Quote.ValidUntil);
        Assert.Contains("/p/os/", r.Link);
        Assert.Contains("/orcamento", r.Link);
        Assert.Contains(QuoteEventKeys.Sent, s.Despachante.Chaves);
    }

    [Fact]
    public async Task EnviarLevaTextoETelefoneQuandoATelaOsInforma()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);

        await s.Quotes.EnviarAsync(banco.TenantId, os.Id, new QuoteService.PedidoDeEnvio(
            Telefone: "5585988887777", Mensagem: "Sidney, o orçamento ficou em R$ 189,90.",
            Papel: UserRole.Receptionist, AtorId: banco.RecepcaoId), default);

        var evento = s.Despachante.Ultimo(QuoteEventKeys.Sent);
        Assert.NotNull(evento);
        Assert.Equal("5585988887777", evento!.Variables[DomainEventKeys.TelefoneCliente]);
        Assert.Equal("Sidney, o orçamento ficou em R$ 189,90.", evento.Variables[DomainEventKeys.TextoPronto]);
        Assert.Equal(189.90m, evento.Variables["orcamento.total"]);
        Assert.NotNull(evento.Variables["orcamento.link"]);
    }

    [Fact]
    public async Task MecanicoSemFlagNaoEnviaOrcamento()
    {
        using var banco = new OrcamentoBanco(s => s.MechanicCanSendQuote = false);
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.MecanicoId, "Mecânico", null, default);

        var r = await s.Quotes.EnviarAsync(banco.TenantId, os.Id, new QuoteService.PedidoDeEnvio(
            Papel: UserRole.Mechanic, AtorId: banco.MecanicoId), default);

        Assert.False(r.Ok);
        Assert.Equal(CodigosDeOrcamento.SemPermissao, r.Erro!.Code);
    }

    [Fact]
    public async Task EstimativaNaoMudaOStatusDaOs()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s, ServiceOrderStatus.Contact);

        var (quote, _, erro) = await s.Quotes.CriarAsync(
            new QuoteService.CriarOrcamento(banco.TenantId, os.Id, Estimativa: true), default);
        Assert.Null(erro);
        Assert.True(quote!.IsEstimate);

        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);

        var r = await s.Quotes.EnviarAsync(banco.TenantId, os.Id, new QuoteService.PedidoDeEnvio(
            Papel: UserRole.Receptionist, AtorId: banco.RecepcaoId), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        Assert.Null(r.TransicaoAplicada);
        Assert.Equal(ServiceOrderStatus.Contact, r.Os!.Status);
        Assert.Equal(QuoteStatus.Sent, r.Quote!.Status);
    }

    [Fact]
    public async Task EstimativaSoExisteAntesDoCarroChegar()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        var (_, _, erro) = await s.Quotes.CriarAsync(
            new QuoteService.CriarOrcamento(banco.TenantId, os.Id, Estimativa: true), default);

        Assert.NotNull(erro);
        Assert.Equal(CodigosDeOrcamento.OperacaoInvalida, erro!.Code);
    }

    // ── RN-14: rounds ──

    [Fact]
    public async Task ItemNovoNaExecucaoEntraNoRoundSeguinte()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s, ServiceOrderStatus.InProgress);

        var r = await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(Descricao: "Fluido de freio", PrecoUnitario: 149.90m, Urgencia: Urgency.Safety),
            banco.MecanicoId, "Mecânico", null, default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        Assert.Equal(2, r.Itens[0].Round);
        Assert.True(r.Quote!.CurrentRound == 1, "o round corrente só avança quando o round é enviado");
        Assert.Contains(QuoteEventKeys.AdditionalPending, s.Despachante.Chaves);

        var osAtual = await db.ServiceOrders.FirstAsync(o => o.Id == os.Id);
        Assert.True(osAtual.HasPendingQuote);
        Assert.Equal(ServiceOrderStatus.InProgress, osAtual.Status);
    }

    [Fact]
    public async Task DoisItensNaExecucaoFicamNoMesmoRound()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s, ServiceOrderStatus.InProgress);

        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(Descricao: "Fluido de freio", PrecoUnitario: 149.90m),
            banco.MecanicoId, "Mecânico", null, default);
        var segundo = await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(Descricao: "Palhetas", PrecoUnitario: 69.90m),
            banco.MecanicoId, "Mecânico", null, default);

        Assert.Equal(2, segundo.Itens[0].Round);
    }

    [Fact]
    public async Task EnviarRoundAvancaOCorrenteEPedeAutorizacao()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s, ServiceOrderStatus.InProgress);

        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(Descricao: "Fluido de freio", PrecoUnitario: 149.90m),
            banco.MecanicoId, "Mecânico", null, default);
        s.Despachante.Eventos.Clear();

        var r = await s.Quotes.EnviarRoundAsync(banco.TenantId, os.Id,
            new QuoteService.PedidoDeEnvio(Papel: UserRole.Receptionist, AtorId: banco.RecepcaoId), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        Assert.Equal(2, r.Quote!.CurrentRound);
        Assert.Equal(ServiceOrderStatus.InProgress, r.Os!.Status);
        Assert.Contains(QuoteEventKeys.AdditionalAuthorization, s.Despachante.Chaves);
    }

    [Fact]
    public async Task RoundSemItemPendenteNaoEhEnviado()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s, ServiceOrderStatus.InProgress);

        await s.Quotes.CriarAsync(new QuoteService.CriarOrcamento(banco.TenantId, os.Id), default);

        var r = await s.Quotes.EnviarRoundAsync(banco.TenantId, os.Id, new QuoteService.PedidoDeEnvio(), default);

        Assert.False(r.Ok);
        Assert.Equal(CodigosDeOrcamento.OrcamentoVazio, r.Erro!.Code);
    }

    // ── RN-15: nova versão ──

    [Fact]
    public async Task NovaVersaoSupersedeAAnteriorECopiaItens()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);
        var v1 = await s.Quotes.VigenteAsync(banco.TenantId, os.Id, default, rastrear: false);

        var (v2, erro) = await s.Quotes.NovaVersaoAsync(banco.TenantId, os.Id, banco.RecepcaoId, "Recepção", null, default);

        Assert.Null(erro);
        Assert.Equal(2, v2!.Version);
        Assert.Equal(QuoteStatus.Draft, v2.Status);

        var anterior = await db.Quotes.AsNoTracking().FirstAsync(q => q.Id == v1!.Id);
        Assert.Equal(QuoteStatus.Superseded, anterior.Status);

        var itens = await s.Quotes.ItensAsync(banco.TenantId, v2.Id, default, rastrear: false);
        Assert.Single(itens);
        Assert.Equal(189.90m, itens[0].UnitPrice);

        // A vigente passa a ser a v2 (o mesmo critério da ponte do módulo `os`).
        var vigente = await s.Quotes.VigenteAsync(banco.TenantId, os.Id, default, rastrear: false);
        Assert.Equal(2, vigente!.Version);
    }

    [Fact]
    public async Task NovaVersaoMantemItensAprovados()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        var criados = await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);
        await s.Quotes.EnviarAsync(banco.TenantId, os.Id,
            new QuoteService.PedidoDeEnvio(Papel: UserRole.Receptionist, AtorId: banco.RecepcaoId), default);

        await s.Aprovacao.DecidirAsync(new QuoteApprovalService.PedidoDeDecisao(
            banco.TenantId, os.Id, [new QuoteApprovalService.Decisao(criados.Itens[0].Id, ApprovalStatus.Approved)],
            "Sidney Mota", DecisionChannel.PublicLink, AcceptanceMethod.PublicLink), default);

        // Com item aprovado e orçamento aprovado, a nova versão é barrada (RN-15).
        var (_, erro) = await s.Quotes.NovaVersaoAsync(banco.TenantId, os.Id, banco.GerenteId, "Gerente", null, default);
        Assert.NotNull(erro);
        Assert.Equal(CodigosDeOrcamento.OperacaoInvalida, erro!.Code);

        // Depois de expirar/recusar, a nova versão sai e mantém o item aprovado.
        var quote = await s.Quotes.VigenteAsync(banco.TenantId, os.Id, default);
        quote!.Status = QuoteStatus.Expired;
        await db.SaveChangesAsync();

        var (v2, erro2) = await s.Quotes.NovaVersaoAsync(banco.TenantId, os.Id, banco.GerenteId, "Gerente", null, default);
        Assert.Null(erro2);
        var itens = await s.Quotes.ItensAsync(banco.TenantId, v2!.Id, default, rastrear: false);
        Assert.Equal(ApprovalStatus.Approved, itens[0].ApprovalStatus);
    }

    // ── validade ──

    [Fact]
    public async Task RenovarValidadeVoltaParaEnviado()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);
        await s.Quotes.EnviarAsync(banco.TenantId, os.Id,
            new QuoteService.PedidoDeEnvio(Papel: UserRole.Receptionist, AtorId: banco.RecepcaoId), default);

        var quote = await s.Quotes.VigenteAsync(banco.TenantId, os.Id, default);
        quote!.Status = QuoteStatus.Expired;
        quote.ValidUntil = DateTime.UtcNow.AddDays(-1);
        quote.ReminderSentAt = DateTime.UtcNow.AddDays(-2);
        await db.SaveChangesAsync();

        var (renovada, erro) = await s.Quotes.RenovarValidadeAsync(banco.TenantId, os.Id, 15,
            banco.RecepcaoId, "Recepção", null, default);

        Assert.Null(erro);
        Assert.Equal(QuoteStatus.Sent, renovada!.Status);
        Assert.True(renovada.ValidUntil > DateTime.UtcNow.AddDays(14));
        Assert.Null(renovada.ReminderSentAt);
    }

    // ── itens: edição e remoção ──

    [Fact]
    public async Task ItemAprovadoSoEhEditadoPelaGerencia()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        var criados = await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);
        var item = await db.QuoteItems.FirstAsync(i => i.Id == criados.Itens[0].Id);
        item.ApprovalStatus = ApprovalStatus.Approved;
        await db.SaveChangesAsync();

        var semPermissao = await s.Quotes.AtualizarItemAsync(banco.TenantId, os.Id, item.Id,
            new QuoteService.EdicaoDeItem(PrecoUnitario: 100m), podeEditarAprovado: false,
            podeDescontoAcimaDoLimite: false, banco.RecepcaoId, "Recepção", null, default);
        Assert.Equal(CodigosDeOrcamento.SemPermissao, semPermissao.Erro!.Code);

        var comPermissao = await s.Quotes.AtualizarItemAsync(banco.TenantId, os.Id, item.Id,
            new QuoteService.EdicaoDeItem(PrecoUnitario: 100m), podeEditarAprovado: true,
            podeDescontoAcimaDoLimite: true, banco.GerenteId, "Gerente", null, default);
        Assert.Null(comPermissao.Erro);
        Assert.Equal(100m, comPermissao.Item!.UnitPrice);
    }

    [Fact]
    public async Task ItemJaDecididoNaoEhExcluido()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        var criados = await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);
        var item = await db.QuoteItems.FirstAsync(i => i.Id == criados.Itens[0].Id);
        item.ApprovalStatus = ApprovalStatus.Rejected;
        await db.SaveChangesAsync();

        var (_, _, erro) = await s.Quotes.RemoverItemAsync(banco.TenantId, os.Id, item.Id,
            banco.RecepcaoId, "Recepção", null, default);

        Assert.NotNull(erro);
        Assert.Equal(CodigosDeOrcamento.OperacaoInvalida, erro!.Code);
    }

    [Fact]
    public async Task RemoverItemRecalculaTotaisDaOs()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        var criados = await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);

        var (quote, totais, erro) = await s.Quotes.RemoverItemAsync(banco.TenantId, os.Id, criados.Itens[0].Id,
            banco.RecepcaoId, "Recepção", null, default);

        Assert.Null(erro);
        Assert.Equal(0m, quote!.Total);
        Assert.Equal(0, totais.Itens);
    }

    [Fact]
    public async Task OrcamentoDeOutraOficinaNaoEhVisto()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);

        var deOutroTenant = await s.Quotes.VigenteAsync(banco.OutroTenantId, os.Id, default, rastrear: false);
        Assert.Null(deOutroTenant);
    }
}
