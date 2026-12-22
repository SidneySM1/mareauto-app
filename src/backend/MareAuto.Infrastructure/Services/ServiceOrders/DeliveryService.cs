using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Finance;
using MareAuto.Infrastructure.Services.Maintenance;
using MareAuto.Infrastructure.Services.Vehicles;
using MareAuto.Infrastructure.Services.Warranties;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.ServiceOrders;

/// <summary>
/// Entrega do veículo (OS-11; T26) — a transição com mais efeitos do sistema. Três caminhos de
/// aceite, todos pelo MESMO <c>AcceptanceRecord</c>:
/// <list type="number">
///   <item>assinatura na tela, retirada por terceiro ou recusa com testemunha: conclui na hora;</item>
///   <item>link no celular do cliente: grava o RASCUNHO (<c>DeliveryDraftJson</c>), marca
///   <c>DeliverySignatureRequestedAt</c>, manda o link e devolve 202 — a OS CONTINUA <c>Ready</c>;</item>
///   <item>a tela interna, em polling, volta com o <c>aceiteId</c> do aceite público e conclui T26
///   usando rascunho + corpo.</item>
/// </list>
///
/// Efeitos (DOMINIO §3 T26 e RN-26/27/29): km de saída em <c>VehicleMileageLog(Delivery)</c>,
/// conferência dos itens (<c>Done</c>/<c>Skipped</c> com motivo), <c>MaintenanceRecord</c> por item
/// com tipo preventivo (chama <see cref="IMaintenanceRecordService"/>, que recalcula o plano),
/// <c>Customer.LastVisitAt</c>, snapshot do termo, documento fiscal e garantia original acionada no
/// retorno. Garantias novas e comissões são dos módulos <c>garantia</c> e <c>financeiro</c>.
/// </summary>
public sealed class DeliveryService
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IActivityLogger _log;
    private readonly IServiceOrderService _os;
    private readonly AcceptanceService _aceites;
    private readonly OsBridge _ponte;
    private readonly OsLinks _links;
    private readonly OsTermos _termos;
    private readonly MileageService? _km;
    private readonly IMaintenanceRecordService? _manutencao;
    private readonly IWarrantyService? _garantias;
    private readonly ICommissionService? _comissoes;

    // `IWarrantyService` é OPCIONAL (resolvido com GetService, não GetRequiredService): o módulo `os`
    // tem de continuar compilando e rodando sem o `garantia`. Sem ele, a garantia simplesmente não
    // nasce aqui — o job do próprio `garantia` varre as OS entregues e gera em até 5 minutos. Com
    // ele, nasce na MESMA transação de T26, que é o certo: a entrega e a garantia que ela gera não
    // podem existir uma sem a outra.
    public DeliveryService(AppDbContext db, IUnitOfWork uow, IActivityLogger log, IServiceOrderService os,
        AcceptanceService aceites, OsBridge ponte, OsLinks links, OsTermos termos,
        MileageService? km = null, IMaintenanceRecordService? manutencao = null,
        IWarrantyService? garantias = null, ICommissionService? comissoes = null)
    {
        _db = db;
        _uow = uow;
        _log = log;
        _os = os;
        _aceites = aceites;
        _ponte = ponte;
        _links = links;
        _termos = termos;
        _km = km;
        _manutencao = manutencao;
        _garantias = garantias;
        _comissoes = comissoes;
    }

    // ───────────────────────── contratos ─────────────────────────

    /// <summary>Item na conferência da entrega.</summary>
    public sealed record ItemDaEntrega(Guid QuoteItemId, bool Executado, string? Justificativa = null);

    /// <summary>Dados do aceite informados pela tela.</summary>
    public sealed record AceiteDaEntrega(
        AcceptanceMethod Metodo,
        string? NomeAssinante = null,
        string? AssinaturaBase64 = null,
        string? Documento = null,
        string? Vinculo = null,
        Guid? AceiteId = null);

    /// <summary>Documento fiscal anexado na entrega.</summary>
    public sealed record FiscalDaEntrega(FiscalDocumentType Tipo, string? Numero = null, DateTime? EmitidaEm = null, string? Url = null);

    /// <summary>Pedido de entrega (corpo de <c>POST /api/os/{id}/entrega</c>).</summary>
    public sealed record PedidoDeEntrega(
        Guid TenantId,
        Guid OsId,
        int? KmSaida,
        IReadOnlyList<ItemDaEntrega> Itens,
        bool PertencesConferidos,
        AceiteDaEntrega Aceite,
        FiscalDaEntrega? Fiscal = null,
        bool CorrigirKm = false,
        bool? PagarDepois = null,
        uint? RowVersion = null,
        UserRole? Papel = null,
        Guid? AtorId = null,
        string? AtorNome = null,
        string? Ip = null,
        string? UserAgent = null,
        string? MensagemDoLink = null);

    /// <summary>Linha da pré-conferência (GET da entrega).</summary>
    public sealed record ItemConferido(Guid QuoteItemId, string Descricao, string Tipo, string Urgencia,
        string Execucao, bool Executado, decimal Total, string? MotivoDeNaoFeito, Guid? MaintenanceTypeId,
        decimal Quantidade = 1m);

    /// <summary>Garantia que SERÁ gerada na entrega (previsão; quem gera é o módulo <c>garantia</c>).</summary>
    public sealed record GarantiaPrevista(Guid QuoteItemId, string Descricao, DateOnly? Ate, int? AteKm);

    /// <summary>Estado da assinatura remota, que a tela consulta em polling de 5 s (API §7).</summary>
    public sealed record AssinaturaPendente(DateTime SolicitadoEm, string LinkPublico, AceiteResumo? Aceite);

    public sealed record AceiteResumo(Guid Id, string Nome, DateTime AceitoEm, string Metodo);

    /// <summary>Pré-conferência completa da entrega.</summary>
    public sealed record PreConferencia(
        Guid OsId,
        int Numero,
        int? KmEntrada,
        int? KmSaidaSugerido,
        string? Pertences,
        decimal Total,
        decimal Saldo,
        bool FinanceiroLigado,
        string Termo,
        IReadOnlyList<ItemConferido> Itens,
        IReadOnlyList<GarantiaPrevista> Garantias,
        JsonElement? Rascunho,
        AssinaturaPendente? AguardandoAssinatura,
        string? NomeSugerido,
        string LinkPublico);

    // ───────────────────────── pré-conferência ─────────────────────────

    public async Task<PreConferencia?> PreConferenciaAsync(Guid tenantId, Guid osId, CancellationToken ct)
    {
        var os = await _db.ServiceOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return null;

        var settings = await SettingsAsync(tenantId, ct);
        var itens = await _ponte.ItensAsync(tenantId, osId, ct);
        var cliente = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == os.CustomerId, ct);
        var veiculo = await _db.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.Id == os.VehicleId, ct);

        var aprovados = itens.Where(i => i.Aprovacao == "Approved").ToList();
        var conferidos = aprovados.Select(i => new ItemConferido(
            i.Id, i.Descricao, i.Tipo, i.Urgencia, i.Execucao,
            Executado: i.Execucao == "Done",
            i.Total, i.MotivoDeNaoFeito, i.MaintenanceTypeId, i.Quantidade)).ToList();

        var entregaEm = DateOnly.FromDateTime(DateTime.UtcNow);
        var kmSaida = os.MileageOut ?? veiculo?.CurrentMileage ?? os.MileageIn;
        var garantias = aprovados
            .Where(i => i.Tipo is "Labor" or "Part" or "ThirdParty")
            .Select(i => new GarantiaPrevista(
                i.Id, i.Descricao,
                entregaEm.AddDays(i.WarrantyDays ?? settings.DefaultWarrantyDays),
                (kmSaida ?? 0) + (i.WarrantyKm ?? settings.DefaultWarrantyKm)))
            .ToList();

        var aceite = await _aceites.AceiteDeEntregaAsync(tenantId, osId, ct);
        AssinaturaPendente? pendente = null;
        if (os.DeliverySignatureRequestedAt is { } solicitado)
            pendente = new AssinaturaPendente(solicitado, _links.AssinaturaDeEntrega(os),
                aceite is null ? null : new AceiteResumo(aceite.Id, aceite.SignerName, aceite.AcceptedAt, aceite.Method.ToString()));

        JsonElement? rascunho = null;
        if (!string.IsNullOrWhiteSpace(os.DeliveryDraftJson))
        {
            try { rascunho = JsonDocument.Parse(os.DeliveryDraftJson).RootElement.Clone(); }
            catch (JsonException) { rascunho = null; }
        }

        return new PreConferencia(
            os.Id, os.Number, os.MileageIn, kmSaida, os.ItemsLeftInVehicle,
            os.Total, os.Saldo, settings.FinanceEnabled,
            await _termos.TermoDeEntregaAsync(os, ct),
            conferidos, garantias, rascunho, pendente,
            cliente?.Name, _links.Acompanhamento(os));
    }

    // ───────────────────────── assinatura remota ─────────────────────────

    /// <summary>
    /// Guarda o rascunho e manda o link de assinatura ao cliente (<c>service_order.manual_message</c>,
    /// com o texto padrão de <c>Rotulos</c> que a recepção pode editar). A OS continua <c>Ready</c>:
    /// 202 <c>{aguardandoAssinatura:true}</c>.
    /// </summary>
    public async Task<(bool Aguardando, AssinaturaPendente? Estado, OsErro? Erro)> PedirAssinaturaAsync(
        PedidoDeEntrega pedido, CancellationToken ct)
    {
        var os = await _db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == pedido.OsId && o.TenantId == pedido.TenantId, ct);
        if (os is null) return (false, null, new OsErro(CodigosDeErro.NaoEncontrado, "OS não encontrada."));
        if (os.Status != ServiceOrderStatus.Ready)
            return (false, null, new OsErro(CodigosDeErro.TransicaoInvalida,
                "A OS precisa estar Pronto para enviar o termo de entrega."));

        var jaAssinado = await _aceites.AceiteDeEntregaAsync(pedido.TenantId, pedido.OsId, ct);
        if (jaAssinado is not null)
            return (false, null, new OsErro(CodigosDeErro.EntregaJaAssinada, "O termo desta entrega já foi assinado."));

        os.DeliveryDraftJson = JsonSerializer.Serialize(new
        {
            kmSaida = pedido.KmSaida,
            itens = pedido.Itens,
            pertencesConferidos = pedido.PertencesConferidos,
            fiscal = pedido.Fiscal,
            pagarDepois = pedido.PagarDepois,
            corrigirKm = pedido.CorrigirKm,
            pedidoEm = DateTime.UtcNow,
            pedidoPor = pedido.AtorId,
        }, Json);
        os.DeliverySignatureRequestedAt = DateTime.UtcNow;
        os.DeliveryTermText = await _termos.TermoDeEntregaAsync(os, ct);

        var link = _links.AssinaturaDeEntrega(os);
        var cliente = await _db.Customers.FirstOrDefaultAsync(c => c.Id == os.CustomerId && c.TenantId == os.TenantId, ct);
        var veiculo = await _db.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.Id == os.VehicleId, ct);

        var texto = string.IsNullOrWhiteSpace(pedido.MensagemDoLink)
            ? TextoPadraoDoConvite(cliente?.PrimeiroNome ?? "Olá", DescricaoDoVeiculo(veiculo), os.Number, link)
            : pedido.MensagemDoLink!;

        if (cliente is not null && !string.IsNullOrWhiteSpace(cliente.Phone))
            _db.AddEvent(new ServiceOrderManualMessageEvent(os.TenantId, cliente.Id, texto, cliente.Phone, os.Id,
                pedido.AtorId, veiculoModelo: veiculo?.ModelFamily, osNumero: os.Number));

        _log.Log(os.TenantId, pedido.AtorId, pedido.AtorNome ?? "Usuário", OsEventKeys.EntidadeOs, os.Id,
            "entrega.assinatura_solicitada", new { link, kmSaida = pedido.KmSaida });

        await _uow.CommitAsync(ct);
        return (true, new AssinaturaPendente(os.DeliverySignatureRequestedAt!.Value, link, null), null);
    }

    /// <summary>Desfaz o pedido de assinatura remota (a recepção trocou de método).</summary>
    public async Task<OsErro?> CancelarAssinaturaAsync(Guid tenantId, Guid osId, Guid? atorId, string? atorNome, CancellationToken ct)
    {
        var os = await _db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return new OsErro(CodigosDeErro.NaoEncontrado, "OS não encontrada.");

        os.DeliverySignatureRequestedAt = null;
        os.DeliveryDraftJson = null;

        _log.Log(tenantId, atorId, atorNome ?? "Usuário", OsEventKeys.EntidadeOs, os.Id, "entrega.assinatura_cancelada", null);
        await _uow.CommitAsync(ct);
        return null;
    }

    /// <summary>
    /// Aceite do termo pelo PRÓPRIO CLIENTE em <c>/p/os/{token}</c> (API §7.1). Só grava a prova; a
    /// entrega é concluída pela tela interna com o <c>aceiteId</c> devolvido aqui.
    /// </summary>
    public async Task<(AcceptanceRecord? Aceite, OsErro? Erro)> AceitarPeloLinkAsync(
        ServiceOrder os, string nome, string? assinaturaBase64, string? ip, string? userAgent, CancellationToken ct)
    {
        if (os.Status != ServiceOrderStatus.Ready || os.DeliverySignatureRequestedAt is null)
            return (null, new OsErro(CodigosDeErro.EntregaNaoDisponivel,
                "O termo de entrega ainda não está disponível para assinatura."));

        var existente = await _aceites.AceiteDeEntregaAsync(os.TenantId, os.Id, ct);
        if (existente is not null)
            return (null, new OsErro(CodigosDeErro.EntregaJaAssinada, "Este termo já foi assinado."));

        var termo = string.IsNullOrWhiteSpace(os.DeliveryTermText)
            ? await _termos.TermoDeEntregaAsync(os, ct)
            : os.DeliveryTermText!;

        var itens = await _ponte.ItensAsync(os.TenantId, os.Id, ct);
        var conteudo = itens.Where(i => i.Aprovacao == "Approved").Select(i => $"{i.Descricao}:{i.Total}").ToList();

        var (aceite, erro) = await _aceites.RegistrarAsync(new AcceptanceService.PedidoDeAceite(
            TenantId: os.TenantId,
            OsId: os.Id,
            Tipo: AcceptanceKind.Delivery,
            Metodo: AcceptanceMethod.PublicLink,
            NomeAssinante: nome,
            Canal: DecisionChannel.PublicLink,
            Ip: ip,
            UserAgent: userAgent,
            TermoTexto: termo,
            ConteudoAceito: conteudo,
            AssinaturaBase64: assinaturaBase64,
            AtorId: null,
            AtorNome: "Cliente"), ct);

        if (erro is not null) return (null, erro);

        await _uow.CommitAsync(ct);
        return (aceite, null);
    }

    // ───────────────────────── T26 ─────────────────────────

    /// <summary>Resultado da entrega concluída.</summary>
    public sealed record ResultadoDaEntrega(
        ServiceOrder Os,
        IReadOnlyList<GarantiaPrevista> Garantias,
        int RegistrosDeManutencao,
        IReadOnlyList<string> Eventos,
        int Comissoes = 0);

    /// <summary>
    /// Conclui a entrega (T26). Quando o aceite foi pelo link, <paramref name="pedido"/> traz o
    /// <c>AceiteId</c> e o rascunho completa o que a tela não reenviou.
    /// </summary>
    public async Task<(ResultadoDaEntrega? Resultado, OsErro? Erro)> ConcluirAsync(PedidoDeEntrega pedido, CancellationToken ct)
    {
        var os = await _db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == pedido.OsId && o.TenantId == pedido.TenantId, ct);
        if (os is null) return (null, new OsErro(CodigosDeErro.NaoEncontrado, "OS não encontrada."));

        var settings = await SettingsAsync(pedido.TenantId, ct);
        var efetivo = ComRascunho(pedido, os);

        if (efetivo.KmSaida is null)
            return (null, new OsErro(CodigosDeErro.KmSaidaInvalido, "Informe o km de saída do veículo."));
        if (os.MileageIn is { } entrada && efetivo.KmSaida < entrada && !efetivo.CorrigirKm)
            return (null, new OsErro(CodigosDeErro.KmSaidaInvalido,
                $"O km de saída ({efetivo.KmSaida}) é menor que o de entrada ({entrada}). Confirme a correção para seguir."));

        // RN-26: com Financeiro ligado só entrega quitada ou com "pagar depois" autorizado.
        var pagamentoEmOrdem = !settings.FinanceEnabled
                               || os.PaidTotal >= os.Total
                               || efetivo.PagarDepois == true
                               || os.PaymentStatus is PaymentStatus.Paid or PaymentStatus.Later;
        if (!pagamentoEmOrdem)
            return (null, new OsErro(CodigosDeErro.PagamentoPendente,
                "Com o módulo Financeiro ligado, a entrega exige pagamento total ou 'Pagar depois' autorizado.",
                Saldo: os.Saldo));

        // O aceite: já existe (link público) ou nasce agora.
        AcceptanceRecord? aceite = null;
        if (efetivo.Aceite.AceiteId is { } aceiteId)
        {
            aceite = await _db.AcceptanceRecords
                .FirstOrDefaultAsync(a => a.Id == aceiteId && a.TenantId == pedido.TenantId && a.ServiceOrderId == os.Id, ct);
            if (aceite is null)
                return (null, new OsErro(CodigosDeErro.AceiteIncompleto, "O aceite informado não foi encontrado nesta OS."));
        }
        else
        {
            var termo = await _termos.TermoDeEntregaAsync(os, ct);
            var itensDaQuote = await _ponte.ItensAsync(pedido.TenantId, os.Id, ct);
            var conteudo = itensDaQuote.Where(i => i.Aprovacao == "Approved").Select(i => $"{i.Descricao}:{i.Total}").ToList();

            var (novo, erroAceite) = await _aceites.RegistrarAsync(new AcceptanceService.PedidoDeAceite(
                TenantId: pedido.TenantId,
                OsId: os.Id,
                Tipo: AcceptanceKind.Delivery,
                Metodo: efetivo.Aceite.Metodo,
                NomeAssinante: efetivo.Aceite.NomeAssinante ?? string.Empty,
                Documento: efetivo.Aceite.Documento,
                Vinculo: efetivo.Aceite.Vinculo,
                TestemunhaId: efetivo.AtorId,
                Ip: efetivo.Ip,
                UserAgent: efetivo.UserAgent,
                TermoTexto: termo,
                ConteudoAceito: conteudo,
                AssinaturaBase64: efetivo.Aceite.AssinaturaBase64,
                AtorId: efetivo.AtorId,
                AtorNome: efetivo.AtorNome), ct);

            if (erroAceite is not null) return (null, erroAceite);
            aceite = novo;
        }

        // Conferência dos itens (RN-24): Done / Skipped com motivo. Vai antes da transição porque T23
        // e T26 leem o estado de execução dos itens.
        var semJustificativa = efetivo.Itens.FirstOrDefault(i => !i.Executado && string.IsNullOrWhiteSpace(i.Justificativa));
        if (semJustificativa is not null)
            return (null, new OsErro(CodigosDeErro.Validacao,
                "Item não executado precisa de justificativa — ela vai no termo de entrega."));

        if (efetivo.Itens.Count > 0)
            await _ponte.AplicarConferenciaAsync(pedido.TenantId,
                efetivo.Itens.Select(i => (i.QuoteItemId, i.Executado, i.Justificativa)).ToList(), DateTime.UtcNow, ct);

        // Dados da entrega no agregado.
        os.MileageOut = efetivo.KmSaida;
        os.DeliveryTermText = aceite?.TermTextSnapshot ?? os.DeliveryTermText ?? await _termos.TermoDeEntregaAsync(os, ct);
        if (efetivo.Fiscal is { } fiscal)
        {
            os.FiscalDocumentType = fiscal.Tipo;
            os.FiscalDocumentNumber = Corta(fiscal.Numero, 60);
            os.FiscalDocumentIssuedAt = fiscal.EmitidaEm ?? (fiscal.Tipo == FiscalDocumentType.None ? null : DateTime.UtcNow);
            os.FiscalDocumentUrl = Corta(fiscal.Url, 500);
        }
        if (efetivo.PagarDepois == true && settings.FinanceEnabled) os.PaymentStatus = PaymentStatus.Later;
        if (!settings.FinanceEnabled) os.PaymentStatus = PaymentStatus.NotApplicable;

        // A TRANSIÇÃO: quem decide é a máquina de estados, com os fatos já resolvidos aqui.
        var dados = new DadosDaTransicao(
            Papel: efetivo.Papel,
            AtorId: efetivo.AtorId,
            AtorNome: efetivo.AtorNome,
            KmSaida: efetivo.KmSaida,
            CorrigirKm: efetivo.CorrigirKm,
            FatosExtra: f => f with
            {
                KmSaida = efetivo.KmSaida,
                CorrecaoDeKmAutorizada = efetivo.CorrigirKm,
                TemAceiteDeEntrega = true,
                PagamentoEmOrdem = true,
            });

        var transicao = await _os.AplicarEmAsync(os, ServiceOrderStatus.Delivered, dados, ct);
        if (!transicao.Ok) return (null, transicao.Erro);

        // Km de saída no histórico do veículo e Customer.LastVisitAt.
        var veiculo = await _db.Vehicles.FirstOrDefaultAsync(v => v.Id == os.VehicleId && v.TenantId == os.TenantId, ct);
        if (veiculo is not null && _km is not null)
            await _km.RegistrarAsync(veiculo, efetivo.KmSaida!.Value, MileageSource.Delivery, efetivo.AtorId,
                correcao: efetivo.CorrigirKm, motivoCorrecao: "Entrega da OS", osId: os.Id, ct: ct);
        else if (veiculo is not null)
        {
            veiculo.CurrentMileage = Math.Max(veiculo.CurrentMileage, efetivo.KmSaida!.Value);
            veiculo.MileageUpdatedAt = DateTime.UtcNow;
        }

        var cliente = await _db.Customers.FirstOrDefaultAsync(c => c.Id == os.CustomerId && c.TenantId == os.TenantId, ct);
        if (cliente is not null) cliente.LastVisitAt = os.DeliveredAt ?? DateTime.UtcNow;

        // Rascunho cumpriu o papel.
        os.DeliveryDraftJson = null;
        os.DeliverySignatureRequestedAt = null;

        // RN-29 — plano preventivo: um MaintenanceRecord por item Done com tipo de manutenção.
        // Itens Skipped ficam fora (RN-24). O serviço é idempotente por (OS, tipo, item).
        var itensFinais = await _ponte.ItensAsync(pedido.TenantId, os.Id, ct);
        var paraManutencao = itensFinais
            .Where(i => i.Aprovacao == "Approved" && i.Execucao == "Done" && i.MaintenanceTypeId is not null)
            .Select(i => new ItemDeManutencaoExecutado(i.MaintenanceTypeId!.Value, i.Id, i.Descricao))
            .ToList();

        var registros = 0;
        if (paraManutencao.Count > 0 && _manutencao is not null && veiculo is not null)
        {
            var criados = await _manutencao.RegistrarEntregaDeOsAsync(
                os.TenantId, veiculo.Id, os.Id,
                DateOnly.FromDateTime(os.DeliveredAt ?? DateTime.UtcNow),
                os.MileageOut, paraManutencao, efetivo.AtorId, recalcular: true, ct);
            registros = criados.Count;
        }

        // RN-28: a garantia original é acionada quando o retorno é entregue (tabela do módulo `garantia`).
        if (os.WarrantyOfServiceOrderId is { } original)
            await _ponte.MarcarGarantiasAcionadasAsync(os.TenantId, original, os.Id, ct);

        var garantias = itensFinais
            .Where(i => i.Aprovacao == "Approved" && i.Execucao == "Done" && i.Tipo is "Labor" or "Part" or "ThirdParty")
            .Select(i => new GarantiaPrevista(
                i.Id, i.Descricao,
                DateOnly.FromDateTime(os.DeliveredAt ?? DateTime.UtcNow).AddDays(i.WarrantyDays ?? settings.DefaultWarrantyDays),
                (os.MileageOut ?? 0) + (i.WarrantyKm ?? settings.DefaultWarrantyKm)))
            .ToList();

        // RN-27 — a lista acima é só a PREVISÃO que a tela mostra na pré-conferência. Quem GRAVA as
        // ServiceWarranty é o módulo `garantia`, aqui dentro, para a garantia nascer na mesma
        // transação da entrega: `GerarDaEntregaAsync` não commita (é o commit lá embaixo que vale) e
        // é idempotente por item, então a rede de segurança do job não duplica nada.
        var garantiasGravadas = 0;
        if (_garantias is not null)
            garantiasGravadas = (await _garantias.GerarDaEntregaAsync(
                os.TenantId, os.Id, efetivo.AtorId, efetivo.AtorNome, ct)).Count;

        // Comissão pelo mesmo princípio: quem gera é o `financeiro`, aqui dentro, na transação da
        // entrega. Sem o módulo não gera nada; com ele, o job finance.commission_generation fica
        // sem trabalho (a geração é idempotente por item do orçamento). Antes disso a resposta da
        // entrega devolvia comissões = 0 fixo, e o balcão só via o valor até 5 minutos depois.
        var comissoesGeradas = 0;
        if (_comissoes is not null)
            comissoesGeradas = (await _comissoes.GerarDaEntregaAsync(
                os.TenantId, os.Id, efetivo.AtorId, efetivo.AtorNome, ct)).Count;

        _log.Log(os.TenantId, efetivo.AtorId, efetivo.AtorNome ?? "Usuário", OsEventKeys.EntidadeOs, os.Id, "os.entregue",
            new
            {
                kmSaida = os.MileageOut,
                aceite = aceite?.Method.ToString(),
                aceiteId = aceite?.Id,
                itensExecutados = efetivo.Itens.Count(i => i.Executado),
                itensNaoExecutados = efetivo.Itens.Count(i => !i.Executado),
                registrosDeManutencao = registros,
                garantiasGeradas = garantiasGravadas,
                comissoesGeradas,
                fiscal = os.FiscalDocumentType.ToString(),
            });

        await _uow.CommitAsync(ct);
        return (new ResultadoDaEntrega(os, garantias, registros, transicao.Eventos, comissoesGeradas), null);
    }

    // ───────────────────────── utilitários ─────────────────────────

    /// <summary>
    /// Completa o pedido com o que ficou no rascunho (caminho do link público: a tela interna reenvia
    /// só o <c>aceiteId</c>). O que vem no corpo vence o rascunho.
    /// </summary>
    private PedidoDeEntrega ComRascunho(PedidoDeEntrega pedido, ServiceOrder os)
    {
        if (string.IsNullOrWhiteSpace(os.DeliveryDraftJson)) return pedido;

        try
        {
            using var doc = JsonDocument.Parse(os.DeliveryDraftJson);
            var raiz = doc.RootElement;

            var km = pedido.KmSaida;
            if (km is null && raiz.TryGetProperty("kmSaida", out var kmJson) && kmJson.ValueKind == JsonValueKind.Number)
                km = kmJson.GetInt32();

            var itens = pedido.Itens;
            if (itens.Count == 0 && raiz.TryGetProperty("itens", out var itensJson) && itensJson.ValueKind == JsonValueKind.Array)
                itens = itensJson.Deserialize<List<ItemDaEntrega>>(Json) ?? [];

            var fiscal = pedido.Fiscal;
            if (fiscal is null && raiz.TryGetProperty("fiscal", out var fiscalJson) && fiscalJson.ValueKind == JsonValueKind.Object)
                fiscal = fiscalJson.Deserialize<FiscalDaEntrega>(Json);

            var pagarDepois = pedido.PagarDepois;
            if (pagarDepois is null && raiz.TryGetProperty("pagarDepois", out var pdJson) &&
                pdJson.ValueKind is JsonValueKind.True or JsonValueKind.False)
                pagarDepois = pdJson.GetBoolean();

            var corrigir = pedido.CorrigirKm;
            if (!corrigir && raiz.TryGetProperty("corrigirKm", out var cJson) && cJson.ValueKind == JsonValueKind.True)
                corrigir = true;

            var pertences = pedido.PertencesConferidos;
            if (!pertences && raiz.TryGetProperty("pertencesConferidos", out var pJson) && pJson.ValueKind == JsonValueKind.True)
                pertences = true;

            return pedido with
            {
                KmSaida = km,
                Itens = itens,
                Fiscal = fiscal,
                PagarDepois = pagarDepois,
                CorrigirKm = corrigir,
                PertencesConferidos = pertences,
            };
        }
        catch (JsonException)
        {
            return pedido;
        }
    }

    /// <summary>Texto padrão do convite para assinar (espelha <c>Rotulos.ConviteParaAssinarEntrega</c>).</summary>
    public static string TextoPadraoDoConvite(string primeiroNome, string veiculo, int numero, string link) =>
        $"{primeiroNome}, o serviço do seu {veiculo} (OS {numero}) está concluído. " +
        $"Para agilizar a retirada, confira e assine o termo de entrega por aqui: {link}";

    private static string DescricaoDoVeiculo(Vehicle? v) =>
        v is null ? "veículo" : string.IsNullOrWhiteSpace(v.ModelFamily) ? v.Model : v.ModelFamily;

    private async Task<TenantSettings> SettingsAsync(Guid tenantId, CancellationToken ct) =>
        await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct)
        ?? new TenantSettings { TenantId = tenantId };

    private static string? Corta(string? valor, int max)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var limpo = valor.Trim();
        return limpo.Length <= max ? limpo : limpo[..max];
    }
}
