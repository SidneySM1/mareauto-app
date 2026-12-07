using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Services.ServiceOrders;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Os;

/// <summary>
/// Entrega (T26) e o aceite pelo LINK PÚBLICO, que é o caminho novo e o mais fácil de errar: a tela
/// interna guarda o rascunho, o cliente assina no celular dele, e só então a oficina conclui a
/// entrega com o <c>aceiteId</c> — a OS não sai de <c>Ready</c> enquanto isso.
/// </summary>
public class DeliveryTests : IDisposable
{
    private readonly OsBanco _banco;

    public DeliveryTests() => _banco = new OsBanco();

    public void Dispose() => _banco.Dispose();

    // ───────────────────────── assinatura na tela ─────────────────────────

    [Fact]
    public async Task Entrega_com_assinatura_na_tela_conclui_T26_com_todos_os_efeitos()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = await ProntaAsync(s);

        var (resultado, erro) = await s.Entrega.ConcluirAsync(Pedido(os, kmSaida: 147_010), default);

        Assert.Null(erro);
        Assert.NotNull(resultado);
        var entregue = resultado!.Os;
        Assert.Equal(ServiceOrderStatus.Delivered, entregue.Status);
        Assert.NotNull(entregue.DeliveredAt);
        Assert.Equal(147_010, entregue.MileageOut);
        Assert.False(string.IsNullOrWhiteSpace(entregue.DeliveryTermText));
        Assert.Contains(OsEventKeys.Delivered, resultado.Eventos);

        var aceite = await db.AcceptanceRecords.FirstAsync(a => a.ServiceOrderId == os.Id && a.Kind == AcceptanceKind.Delivery);
        Assert.Equal(AcceptanceMethod.ScreenSignature, aceite.Method);
        Assert.Equal(64, aceite.DocumentHash.Length);
        Assert.NotNull(aceite.SignatureAttachmentId);

        // Customer.LastVisitAt é o que o Radar usa para medir "há quanto tempo não aparece".
        var cliente = await db.Customers.FirstAsync(c => c.Id == os.CustomerId);
        Assert.NotNull(cliente.LastVisitAt);

        // Km de saída no histórico do veículo.
        var veiculo = await db.Vehicles.FirstAsync(v => v.Id == os.VehicleId);
        Assert.Equal(147_010, veiculo.CurrentMileage);
    }

    [Fact]
    public async Task Entrega_sem_km_de_saida_é_recusada()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = await ProntaAsync(s);

        var (_, erro) = await s.Entrega.ConcluirAsync(Pedido(os, kmSaida: null), default);

        Assert.NotNull(erro);
        Assert.Equal(CodigosDeErro.KmSaidaInvalido, erro!.Code);
    }

    [Fact]
    public async Task Km_de_saida_menor_que_a_entrada_só_passa_com_correcao_confirmada()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = await ProntaAsync(s);

        var (_, erro) = await s.Entrega.ConcluirAsync(Pedido(os, kmSaida: 100), default);
        Assert.NotNull(erro);
        Assert.Equal(CodigosDeErro.KmSaidaInvalido, erro!.Code);

        var (ok, semErro) = await s.Entrega.ConcluirAsync(Pedido(os, kmSaida: 100) with { CorrigirKm = true }, default);
        Assert.Null(semErro);
        Assert.NotNull(ok);
    }

    [Fact]
    public async Task Terceiro_sem_documento_e_recusa_sem_testemunha_devolvem_aceite_incompleto()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = await ProntaAsync(s);

        var terceiro = Pedido(os) with
        {
            Aceite = new DeliveryService.AceiteDaEntrega(AcceptanceMethod.ThirdParty, "João da Silva"),
        };
        var (_, erroTerceiro) = await s.Entrega.ConcluirAsync(terceiro, default);
        Assert.Equal(CodigosDeErro.AceiteIncompleto, erroTerceiro!.Code);

        var recusa = Pedido(os) with
        {
            Aceite = new DeliveryService.AceiteDaEntrega(AcceptanceMethod.Refused, "Sidney Mota"),
            AtorId = null,
        };
        var (_, erroRecusa) = await s.Entrega.ConcluirAsync(recusa, default);
        Assert.Equal(CodigosDeErro.AceiteIncompleto, erroRecusa!.Code);
    }

    [Fact]
    public async Task Retirada_por_terceiro_completa_grava_documento_e_vinculo()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = await ProntaAsync(s);

        var (resultado, erro) = await s.Entrega.ConcluirAsync(Pedido(os) with
        {
            Aceite = new DeliveryService.AceiteDaEntrega(AcceptanceMethod.ThirdParty, "João da Silva",
                Documento: "390.533.447-05", Vinculo: "filho do cliente"),
        }, default);

        Assert.Null(erro);
        Assert.NotNull(resultado);
        var aceite = await db.AcceptanceRecords.FirstAsync(a => a.Kind == AcceptanceKind.Delivery);
        Assert.Equal("39053344705", aceite.SignerDocument);
        Assert.Equal("filho do cliente", aceite.Relationship);
    }

    [Fact]
    public async Task Recusa_de_assinatura_com_testemunha_é_aceita_e_guarda_quem_testemunhou()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = await ProntaAsync(s);

        var (resultado, erro) = await s.Entrega.ConcluirAsync(Pedido(os) with
        {
            Aceite = new DeliveryService.AceiteDaEntrega(AcceptanceMethod.Refused, "Sidney Mota"),
            AtorId = _banco.RecepcaoId,
        }, default);

        Assert.Null(erro);
        Assert.NotNull(resultado);
        var aceite = await db.AcceptanceRecords.FirstAsync(a => a.Kind == AcceptanceKind.Delivery);
        Assert.Equal(AcceptanceMethod.Refused, aceite.Method);
        Assert.Equal(_banco.RecepcaoId, aceite.WitnessUserId);
    }

    [Fact]
    public async Task Com_financeiro_ligado_a_entrega_exige_pagamento_ou_pagar_depois()
    {
        using var banco = new OsBanco(s => s.FinanceEnabled = true);
        using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await ProntaAsync(s, banco);

        // Total devido e nada pago.
        var entidade = await db.ServiceOrders.FirstAsync(o => o.Id == os.Id);
        entidade.Total = 889.90m;
        entidade.PaidTotal = 0m;
        entidade.PaymentStatus = PaymentStatus.Pending;
        await db.SaveChangesAsync();

        var (_, erro) = await s.Entrega.ConcluirAsync(PedidoDe(os, banco), default);
        Assert.NotNull(erro);
        Assert.Equal(CodigosDeErro.PagamentoPendente, erro!.Code);
        Assert.Equal(889.90m, erro.Saldo);

        var (ok, semErro) = await s.Entrega.ConcluirAsync(PedidoDe(os, banco) with { PagarDepois = true }, default);
        Assert.Null(semErro);
        Assert.Equal(PaymentStatus.Later, ok!.Os.PaymentStatus);
    }

    [Fact]
    public async Task Sem_financeiro_o_pagamento_é_informativo()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = await ProntaAsync(s);

        var (resultado, erro) = await s.Entrega.ConcluirAsync(Pedido(os), default);

        Assert.Null(erro);
        Assert.Equal(PaymentStatus.NotApplicable, resultado!.Os.PaymentStatus);
    }

    [Fact]
    public async Task Nota_fiscal_informada_na_entrega_fica_na_os()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = await ProntaAsync(s);

        var (resultado, erro) = await s.Entrega.ConcluirAsync(Pedido(os) with
        {
            Fiscal = new DeliveryService.FiscalDaEntrega(FiscalDocumentType.NFSe, "2026/1234"),
        }, default);

        Assert.Null(erro);
        Assert.Equal(FiscalDocumentType.NFSe, resultado!.Os.FiscalDocumentType);
        Assert.Equal("2026/1234", resultado.Os.FiscalDocumentNumber);
        Assert.NotNull(resultado.Os.FiscalDocumentIssuedAt);
    }

    // ───────────────────────── link público ─────────────────────────

    [Fact]
    public async Task Pedir_assinatura_guarda_rascunho_manda_link_e_mantem_a_os_em_pronto()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = await ProntaAsync(s);

        var (aguardando, estado, erro) = await s.Entrega.PedirAssinaturaAsync(Pedido(os, kmSaida: 147_010) with
        {
            Aceite = new DeliveryService.AceiteDaEntrega(AcceptanceMethod.PublicLink),
        }, default);

        Assert.Null(erro);
        Assert.True(aguardando);
        Assert.NotNull(estado);
        Assert.Contains("/p/os/", estado!.LinkPublico);
        Assert.EndsWith("/entrega", estado.LinkPublico);

        var recarregada = await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Id == os.Id);
        Assert.Equal(ServiceOrderStatus.Ready, recarregada.Status);
        Assert.NotNull(recarregada.DeliverySignatureRequestedAt);
        Assert.False(string.IsNullOrWhiteSpace(recarregada.DeliveryDraftJson));
        Assert.Contains("147010", recarregada.DeliveryDraftJson);

        // O link vai por mensagem avulsa (texto humano, sem template).
        Assert.Contains(OsEventKeys.ManualMessage, s.Despachante.Chaves);
    }

    [Fact]
    public async Task Cliente_assina_pelo_link_e_a_tela_interna_conclui_com_o_aceiteId()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = await ProntaAsync(s);

        await s.Entrega.PedirAssinaturaAsync(Pedido(os, kmSaida: 147_010) with
        {
            Aceite = new DeliveryService.AceiteDaEntrega(AcceptanceMethod.PublicLink),
        }, default);

        // Lado do cliente: resolve o token e assina.
        var token = s.Links.Token(await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Id == os.Id));
        var pelaUrl = await s.Links.ResolverAsync(token, default, rastrear: true);
        Assert.NotNull(pelaUrl);

        var (aceite, erroAceite) = await s.Entrega.AceitarPeloLinkAsync(pelaUrl!, "Sidney Mota",
            "data:image/png;base64,aGVsbG8=", "203.0.113.9", "Mozilla/5.0 (iPhone)", default);

        Assert.Null(erroAceite);
        Assert.NotNull(aceite);
        Assert.Equal(AcceptanceMethod.PublicLink, aceite!.Method);
        Assert.Equal(DecisionChannel.PublicLink, aceite.DecisionChannel);
        Assert.Equal("203.0.113.9", aceite.Ip);
        Assert.Contains("iPhone", aceite.UserAgent);

        // A OS AINDA está Pronto: o aceite não entrega sozinho.
        var aindaPronta = await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Id == os.Id);
        Assert.Equal(ServiceOrderStatus.Ready, aindaPronta.Status);

        // Polling da tela interna encontra o aceite.
        var pre = await s.Entrega.PreConferenciaAsync(_banco.TenantId, os.Id, default);
        Assert.NotNull(pre!.AguardandoAssinatura);
        Assert.NotNull(pre.AguardandoAssinatura!.Aceite);
        Assert.Equal(aceite.Id, pre.AguardandoAssinatura.Aceite!.Id);

        // Conclusão com o aceiteId: o km vem do RASCUNHO, não do corpo.
        var (resultado, erro) = await s.Entrega.ConcluirAsync(new DeliveryService.PedidoDeEntrega(
            TenantId: _banco.TenantId,
            OsId: os.Id,
            KmSaida: null,
            Itens: [],
            PertencesConferidos: true,
            Aceite: new DeliveryService.AceiteDaEntrega(AcceptanceMethod.PublicLink, AceiteId: aceite.Id),
            Papel: UserRole.Receptionist,
            AtorId: _banco.RecepcaoId,
            AtorNome: "Recepção Teste"), default);

        Assert.Null(erro);
        Assert.Equal(ServiceOrderStatus.Delivered, resultado!.Os.Status);
        Assert.Equal(147_010, resultado.Os.MileageOut);
        Assert.Null(resultado.Os.DeliveryDraftJson);
        Assert.Null(resultado.Os.DeliverySignatureRequestedAt);
    }

    [Fact]
    public async Task Assinar_duas_vezes_pelo_link_devolve_entrega_ja_assinada()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = await ProntaAsync(s);

        await s.Entrega.PedirAssinaturaAsync(Pedido(os) with
        {
            Aceite = new DeliveryService.AceiteDaEntrega(AcceptanceMethod.PublicLink),
        }, default);

        var rastreada = await db.ServiceOrders.FirstAsync(o => o.Id == os.Id);
        await s.Entrega.AceitarPeloLinkAsync(rastreada, "Sidney Mota", null, null, null, default);

        var (_, erro) = await s.Entrega.AceitarPeloLinkAsync(rastreada, "Sidney Mota", null, null, null, default);
        Assert.NotNull(erro);
        Assert.Equal(CodigosDeErro.EntregaJaAssinada, erro!.Code);
    }

    [Fact]
    public async Task Assinar_sem_a_oficina_ter_pedido_devolve_entrega_nao_disponivel()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = await ProntaAsync(s);

        var rastreada = await db.ServiceOrders.FirstAsync(o => o.Id == os.Id);
        var (_, erro) = await s.Entrega.AceitarPeloLinkAsync(rastreada, "Sidney Mota", null, null, null, default);

        Assert.NotNull(erro);
        Assert.Equal(CodigosDeErro.EntregaNaoDisponivel, erro!.Code);
    }

    [Fact]
    public async Task Cancelar_assinatura_limpa_o_pedido_e_o_rascunho()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = await ProntaAsync(s);

        await s.Entrega.PedirAssinaturaAsync(Pedido(os) with
        {
            Aceite = new DeliveryService.AceiteDaEntrega(AcceptanceMethod.PublicLink),
        }, default);

        var erro = await s.Entrega.CancelarAssinaturaAsync(_banco.TenantId, os.Id, _banco.RecepcaoId, "Recepção", default);
        Assert.Null(erro);

        var recarregada = await db.ServiceOrders.AsNoTracking().FirstAsync(o => o.Id == os.Id);
        Assert.Null(recarregada.DeliverySignatureRequestedAt);
        Assert.Null(recarregada.DeliveryDraftJson);
    }

    [Fact]
    public async Task Pedir_assinatura_em_os_que_nao_esta_pronta_é_recusado()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = (await s.Os.CriarPelaNovaEntradaAsync(EntradaDe(_banco), default)).Os!;

        var (_, _, erro) = await s.Entrega.PedirAssinaturaAsync(Pedido(os) with
        {
            Aceite = new DeliveryService.AceiteDaEntrega(AcceptanceMethod.PublicLink),
        }, default);

        Assert.NotNull(erro);
        Assert.Equal(CodigosDeErro.TransicaoInvalida, erro!.Code);
    }

    // ───────────────────────── pré-conferência e impressão ─────────────────────────

    [Fact]
    public async Task Pre_conferencia_traz_termo_km_e_link()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = await ProntaAsync(s);

        var pre = await s.Entrega.PreConferenciaAsync(_banco.TenantId, os.Id, default);

        Assert.NotNull(pre);
        Assert.Equal(os.Number, pre!.Numero);
        Assert.Equal(146_950, pre.KmEntrada);
        Assert.False(pre.FinanceiroLigado);
        Assert.False(string.IsNullOrWhiteSpace(pre.Termo));
        Assert.Contains("/p/os/", pre.LinkPublico);
        Assert.Equal("Sidney Mota", pre.NomeSugerido);
        Assert.Null(pre.AguardandoAssinatura);
    }

    [Fact]
    public async Task Impressao_sai_com_media_print_e_dados_da_os()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = await ProntaAsync(s);
        await s.Entrega.ConcluirAsync(Pedido(os), default);

        var html = await s.Impressao.HtmlAsync(_banco.TenantId, os.Id, paraCliente: false, default);

        Assert.NotNull(html);
        Assert.Contains("@media print", html);
        Assert.Contains($"OS #{os.Number}", html);
        Assert.Contains("ABC-1D23", html);
        Assert.Contains("Sidney Mota", html);
        // Sem script: a impressão é do navegador.
        Assert.DoesNotContain("<script", html);
    }

    [Fact]
    public async Task Timeline_mistura_status_aceites_e_notas_em_ordem_inversa()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = await ProntaAsync(s);
        await s.Entrega.ConcluirAsync(Pedido(os), default);

        var itens = await s.Timeline.DaOsAsync(_banco.TenantId, os.Id, default);

        Assert.NotEmpty(itens);
        Assert.Contains(itens, i => i.Tipo == "status");
        Assert.Contains(itens, i => i.Tipo == "aceite");
        // Mais recente primeiro.
        Assert.True(itens[0].Quando >= itens[^1].Quando);
    }

    // ───────────────────────── apoio ─────────────────────────

    private static NovaEntrada EntradaDe(OsBanco banco) => new(
        TenantId: banco.TenantId,
        CustomerId: banco.ClienteId,
        VehicleId: banco.VeiculoId,
        Queixa: "Barulho na frente ao frear",
        Km: 146_950,
        Combustivel: 4,
        AtorId: banco.RecepcaoId,
        AtorNome: "Recepção Teste",
        AtorPapel: UserRole.Receptionist);

    private Task<ServiceOrder> ProntaAsync(OsBanco.Servicos s) => ProntaAsync(s, _banco);

    /// <summary>OS levada até <c>Ready</c> pelo caminho da máquina de estados.</summary>
    private static async Task<ServiceOrder> ProntaAsync(OsBanco.Servicos s, OsBanco banco)
    {
        var os = (await s.Os.CriarPelaNovaEntradaAsync(EntradaDe(banco), default)).Os!;
        // Orçamento com um item aprovado e concluído: sem ele T11/T15/T23 são recusadas, e com
        // razão (ver o comentário em OsBanco.DarOrcamentoAprovadoAsync).
        await banco.DarOrcamentoAprovadoAsync(s.Db, os.Id);

        foreach (var (para, papel) in new (ServiceOrderStatus, UserRole)[]
                 {
                     (ServiceOrderStatus.QuoteSent, UserRole.Receptionist),
                     (ServiceOrderStatus.Approved, UserRole.Receptionist),
                     (ServiceOrderStatus.InProgress, UserRole.Mechanic),
                     (ServiceOrderStatus.Ready, UserRole.Mechanic),
                 })
        {
            var r = await s.Os.AplicarTransicaoAsync(new PedidoDeTransicao(
                banco.TenantId, os.Id, para, new DadosDaTransicao(papel, Motivo: "teste")), default);
            Assert.True(r.Ok, $"Transição para {para} falhou: {r.Erro?.Mensagem}");
        }
        return await s.Db.ServiceOrders.FirstAsync(o => o.Id == os.Id);
    }

    private DeliveryService.PedidoDeEntrega Pedido(ServiceOrder os, int? kmSaida = 147_010) => PedidoDe(os, _banco, kmSaida);

    private static DeliveryService.PedidoDeEntrega PedidoDe(ServiceOrder os, OsBanco banco, int? kmSaida = 147_010) => new(
        TenantId: banco.TenantId,
        OsId: os.Id,
        KmSaida: kmSaida,
        Itens: [],
        PertencesConferidos: true,
        Aceite: new DeliveryService.AceiteDaEntrega(AcceptanceMethod.ScreenSignature, "Sidney Mota",
            "data:image/png;base64,aGVsbG8="),
        Papel: UserRole.Receptionist,
        AtorId: banco.RecepcaoId,
        AtorNome: "Recepção Teste",
        Ip: "203.0.113.5",
        UserAgent: "teste");
}
