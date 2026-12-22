using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Domain.ServiceOrders;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Vehicles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.ServiceOrders;

/// <summary>
/// O coração do módulo: criação da OS e TODA mudança de status. A decisão de "pode ou não pode" é
/// sempre da <see cref="ServiceOrderStateMachine"/>; aqui ficam os EFEITOS de cada transição
/// (DOMINIO §3) — número, check-in, km, histórico, <c>ActivityLog</c> e os eventos
/// <c>service_order.*</c> publicados na mesma transação.
///
/// Dependências de outros módulos são OPCIONAIS de propósito (registradas com <c>GetService</c> em
/// <c>AddOs()</c>): sem o módulo <c>veiculos</c> a OS ainda nasce, sem <c>orcamento</c> a ponte
/// <see cref="OsBridge"/> devolve "nada a impedir". É o que permite entregar o <c>os</c> sem esperar
/// os vizinhos.
/// </summary>
public sealed class ServiceOrderService : IServiceOrderService
{
    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IActivityLogger _log;
    private readonly INumberSequence _sequencia;
    private readonly OsBridge _ponte;
    private readonly OsLinks _links;
    private readonly MileageService? _km;
    private readonly ILogger<ServiceOrderService> _logger;

    public ServiceOrderService(
        AppDbContext db,
        IUnitOfWork uow,
        IActivityLogger log,
        INumberSequence sequencia,
        OsBridge ponte,
        OsLinks links,
        ILogger<ServiceOrderService> logger,
        MileageService? km = null)
    {
        _db = db;
        _uow = uow;
        _log = log;
        _sequencia = sequencia;
        _ponte = ponte;
        _links = links;
        _logger = logger;
        _km = km;
    }

    // ───────────────────────── T01: contato ─────────────────────────

    public async Task<ResultadoDeOs> CriarEmContatoAsync(NovaOsEmContato pedido, CancellationToken ct)
    {
        var (cliente, veiculo, erro) = await ClienteEVeiculoAsync(pedido.TenantId, pedido.CustomerId, pedido.VehicleId, ct);
        if (erro is not null) return ResultadoDeOs.Falha(erro);

        var settings = await SettingsAsync(pedido.TenantId, ct);
        var aberta = await OsAbertaDoVeiculoAsync(pedido.TenantId, pedido.VehicleId, ct);

        var fatos = new ServiceOrderStateMachine.Fatos
        {
            Settings = settings,
            ClienteEVeiculoAtivos = cliente!.IsActive && veiculo!.Status == VehicleStatus.Active,
            TemOsAbertaParaVeiculo = aberta is not null && !pedido.CriarMesmoAssim,
            TemQueixa = !string.IsNullOrWhiteSpace(pedido.Queixa),
        };

        var veredicto = ServiceOrderStateMachine.Avaliar(null, ServiceOrderStatus.Contact, pedido.AtorPapel, fatos);
        if (!veredicto.Permitida)
            return ResultadoDeOs.Falha(ErroDeVeredicto(veredicto, aberta));

        var os = new ServiceOrder
        {
            TenantId = pedido.TenantId,
            Number = await _sequencia.NextAsync(pedido.TenantId, NumberSequenceKeys.ServiceOrder, ct),
            CustomerId = pedido.CustomerId,
            VehicleId = pedido.VehicleId,
            BranchId = pedido.BranchId,
            Status = ServiceOrderStatus.Contact,
            Origin = pedido.Origem,
            Priority = pedido.Prioridade,
            QueueRole = pedido.FilaPapel ?? settings.RadarDefaultQueueRole,
            AssignedAgentId = pedido.ResponsavelId,
            RadarSuggestionId = pedido.RadarSuggestionId,
            CustomerComplaint = (pedido.Queixa ?? string.Empty).Trim(),
            LastStatusChangeAt = DateTime.UtcNow,
        };
        os.AtualizarSearchText(veiculo!.Plate, cliente.Name, veiculo.ModelFamily);
        _db.ServiceOrders.Add(os);

        RegistrarHistorico(os, null, ServiceOrderStatus.Contact, pedido.AtorId, pedido.AtorNome, pedido.Queixa);

        _log.Log(os.TenantId, pedido.AtorId, pedido.AtorNome ?? AtorPadrao(pedido.AtorId), OsEventKeys.EntidadeOs, os.Id,
            "os.criada", new { numero = os.Number, status = os.Status.ToString(), origem = os.Origin.ToString(), transicao = "T01" });

        var contexto = await ContextoDeAsync(os, cliente, veiculo, pedido.AtorNome, ct);
        _db.AddEvent(new ServiceOrderContactOpenedEvent(contexto, pedido.AtorId));

        await _uow.CommitAsync(ct);
        return new ResultadoDeOs(os, true, "T01");
    }

    // ───────────────────────── T02 / T04: agendada ─────────────────────────

    public async Task<ResultadoDeOs> GarantirOsAgendadaAsync(OsDeAgendamento pedido, CancellationToken ct)
    {
        var settings = await SettingsAsync(pedido.TenantId, ct);

        // CAMINHO T04: a OS já existe (nasceu em Contato, pelo Radar ou pela recepção). Promove para
        // Agendado em vez de criar uma segunda OS para o mesmo veículo (DOMINIO §3, T04).
        if (pedido.OsId is { } osId)
        {
            var existente = await _db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == pedido.TenantId, ct);
            if (existente is null)
                return ResultadoDeOs.Falha(new OsErro(CodigosDeErro.NaoEncontrado, "OS não encontrada."));

            var dados = new DadosDaTransicao(pedido.AtorPapel, pedido.AtorId, pedido.AtorNome,
                AppointmentId: pedido.AppointmentId);
            var r = await AplicarEmAsync(existente, ServiceOrderStatus.Scheduled, dados, ct);
            if (!r.Ok) return ResultadoDeOs.Falha(r.Erro!);

            if (pedido.PrazoPrometido is not null) existente.PromisedAt = pedido.PrazoPrometido;
            if (pedido.MecanicoId is not null) existente.LeadMechanicId = pedido.MecanicoId;
            if (pedido.BaiaId is not null) existente.BayId = pedido.BaiaId;

            await _uow.CommitAsync(ct);
            return new ResultadoDeOs(existente, false, "T04");
        }

        // CAMINHO T02: nasce direto em Agendado.
        var (cliente, veiculo, erro) = await ClienteEVeiculoAsync(pedido.TenantId, pedido.CustomerId, pedido.VehicleId, ct);
        if (erro is not null) return ResultadoDeOs.Falha(erro);

        var aberta = await OsAbertaDoVeiculoAsync(pedido.TenantId, pedido.VehicleId, ct);
        if (aberta is not null && !pedido.CriarMesmoAssim)
            return ResultadoDeOs.Falha(ErroDeOsAberta(aberta));

        var fatos = new ServiceOrderStateMachine.Fatos { Settings = settings, TemClienteEVeiculo = true };
        var veredicto = ServiceOrderStateMachine.Avaliar(null, ServiceOrderStatus.Scheduled, pedido.AtorPapel, fatos);
        if (!veredicto.Permitida) return ResultadoDeOs.Falha(ErroDeVeredicto(veredicto, aberta));

        var os = new ServiceOrder
        {
            TenantId = pedido.TenantId,
            Number = await _sequencia.NextAsync(pedido.TenantId, NumberSequenceKeys.ServiceOrder, ct),
            CustomerId = pedido.CustomerId,
            VehicleId = pedido.VehicleId,
            BranchId = pedido.BranchId,
            Status = ServiceOrderStatus.Scheduled,
            Origin = pedido.Origem,
            AppointmentId = pedido.AppointmentId,
            LeadMechanicId = pedido.MecanicoId,
            BayId = pedido.BaiaId,
            PromisedAt = pedido.PrazoPrometido,
            CustomerComplaint = (pedido.Queixa ?? "Agendamento").Trim(),
            LastStatusChangeAt = DateTime.UtcNow,
        };
        os.AtualizarSearchText(veiculo!.Plate, cliente!.Name, veiculo.ModelFamily);
        _db.ServiceOrders.Add(os);

        RegistrarHistorico(os, null, ServiceOrderStatus.Scheduled, pedido.AtorId, pedido.AtorNome, pedido.Queixa);

        _log.Log(os.TenantId, pedido.AtorId, pedido.AtorNome ?? AtorPadrao(pedido.AtorId), OsEventKeys.EntidadeOs, os.Id,
            "os.criada", new { numero = os.Number, status = os.Status.ToString(), agendamento = pedido.AppointmentId, transicao = "T02" });

        // `appointment.created` é do módulo `agenda`: ele publica, com os dados do horário.
        await _uow.CommitAsync(ct);
        return new ResultadoDeOs(os, true, "T02");
    }

    // ───────────────────────── T03 / T05 / T07: nova entrada ─────────────────────────

    public async Task<ResultadoDeEntrada> CriarPelaNovaEntradaAsync(NovaEntrada pedido, CancellationToken ct)
    {
        var (cliente, veiculo, erro) = await ClienteEVeiculoAsync(pedido.TenantId, pedido.CustomerId, pedido.VehicleId, ct);
        if (erro is not null) return ResultadoDeEntrada.Falha(erro);

        var settings = await SettingsAsync(pedido.TenantId, ct);
        var avisos = new List<string>();

        // T05/T07: a OS já existe (veio do contato ou do agendamento) — recebe o veículo nela.
        //
        // O ÚLTIMO RECURSO É PROCURAR PELA PRÓPRIA AGENDA, e não é zelo excessivo: quem clica em
        // "Chegou" numa OS agendada nem sempre tem o id dela em mãos (o wizard pode ter sido aberto
        // por `?agendamento=`). Sem esta busca, o pedido chega só com `AgendamentoId`, cai no caminho
        // de criação e nasce uma SEGUNDA OS para o mesmo carro — a agendada fica para trás, aberta,
        // e ninguém liga uma coisa à outra. Fechar isso aqui torna "uma OS por agendamento" uma
        // garantia do servidor, em vez de combinação com o cliente.
        var osExistenteId = pedido.OsContatoId ?? pedido.OsAgendadaId;
        if (osExistenteId is null && pedido.AgendamentoId is { } agendamentoId)
            osExistenteId = await _db.ServiceOrders
                .Where(o => o.TenantId == pedido.TenantId
                            && o.AppointmentId == agendamentoId
                            && o.Status == ServiceOrderStatus.Scheduled)
                .Select(o => (Guid?)o.Id)
                .FirstOrDefaultAsync(ct);
        ServiceOrder? os = null;
        var criada = false;
        string transicao;

        if (osExistenteId is { } id)
        {
            os = await _db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == id && o.TenantId == pedido.TenantId, ct);
            if (os is null) return ResultadoDeEntrada.Falha(new OsErro(CodigosDeErro.NaoEncontrado, "OS de origem não encontrada."));

            var dados = new DadosDaTransicao(pedido.AtorPapel, pedido.AtorId, pedido.AtorNome,
                AppointmentId: pedido.AgendamentoId,
                FatosExtra: f => f with { TemQueixa = !string.IsNullOrWhiteSpace(pedido.Queixa), TemClienteEVeiculo = true });
            var r = await AplicarEmAsync(os, ServiceOrderStatus.CheckedIn, dados, ct);
            if (!r.Ok) return ResultadoDeEntrada.Falha(r.Erro!);
            transicao = r.Transicao!.Codigo;
        }
        else
        {
            var aberta = await OsAbertaDoVeiculoAsync(pedido.TenantId, pedido.VehicleId, ct);
            var fatos = new ServiceOrderStateMachine.Fatos
            {
                Settings = settings,
                TemClienteEVeiculo = true,
                TemQueixa = !string.IsNullOrWhiteSpace(pedido.Queixa),
            };
            var veredicto = ServiceOrderStateMachine.Avaliar(null, ServiceOrderStatus.CheckedIn, pedido.AtorPapel, fatos);
            if (!veredicto.Permitida) return ResultadoDeEntrada.Falha(ErroDeVeredicto(veredicto, aberta));

            if (aberta is not null && !pedido.CriarMesmoAssim)
                return ResultadoDeEntrada.Falha(ErroDeOsAberta(aberta));

            os = new ServiceOrder
            {
                TenantId = pedido.TenantId,
                Number = await _sequencia.NextAsync(pedido.TenantId, NumberSequenceKeys.ServiceOrder, ct),
                CustomerId = pedido.CustomerId,
                VehicleId = pedido.VehicleId,
                BranchId = pedido.BranchId,
                Status = ServiceOrderStatus.CheckedIn,
                Origin = pedido.GarantiaOsId is not null ? ServiceOrderOrigin.Warranty : pedido.Origem,
                WarrantyOfServiceOrderId = pedido.GarantiaOsId,
                AppointmentId = pedido.AgendamentoId,
                LastStatusChangeAt = DateTime.UtcNow,
            };
            _db.ServiceOrders.Add(os);
            RegistrarHistorico(os, null, ServiceOrderStatus.CheckedIn, pedido.AtorId, pedido.AtorNome, pedido.Queixa);
            criada = true;
            transicao = "T03";
        }

        // Dados da entrada (valem para os três caminhos).
        os.CustomerComplaint = (pedido.Queixa ?? os.CustomerComplaint).Trim();
        os.CustomerWaiting = pedido.ClienteAguardando;
        os.Priority = pedido.Prioridade;
        os.PromisedAt = pedido.Prazo ?? os.PromisedAt;
        os.LeadMechanicId = pedido.MecanicoId ?? os.LeadMechanicId;
        os.BayId = pedido.BaiaId ?? os.BayId;
        os.MileageIn = pedido.Km ?? os.MileageIn;
        os.FuelLevelIn = pedido.Combustivel ?? os.FuelLevelIn;
        os.ItemsLeftInVehicle = pedido.ItensDeixados ?? os.ItemsLeftInVehicle;
        os.CheckedInAt = os.CheckedInAt ?? DateTime.UtcNow;
        os.CheckInIncomplete = true;    // OS-03: a entrada é parcial; completa-se em /os/:id/checkin
        os.AtualizarSearchText(veiculo!.Plate, cliente!.Name, veiculo.ModelFamily);

        // CheckInInspection parcial (uma por OS; reentrada não duplica).
        var inspecao = await _db.CheckInInspections.FirstOrDefaultAsync(i => i.ServiceOrderId == os.Id, ct);
        if (inspecao is null)
        {
            inspecao = new CheckInInspection
            {
                TenantId = os.TenantId,
                ServiceOrderId = os.Id,
                Mileage = pedido.Km ?? veiculo.CurrentMileage,
                FuelLevel = pedido.Combustivel ?? 4,
                PerformedById = pedido.AtorId,
                PerformedAt = DateTime.UtcNow,
                CustomerPresent = pedido.ClientePresente,
            };
            _db.CheckInInspections.Add(inspecao);
        }
        else
        {
            inspecao.Mileage = pedido.Km ?? inspecao.Mileage;
            inspecao.FuelLevel = pedido.Combustivel ?? inspecao.FuelLevel;
        }

        // Km de entrada: VehicleMileageLog(CheckIn) pelo serviço do módulo `veiculos`, que mantém
        // CurrentMileage e a média diária (RN-06). Km menor avisa e não bloqueia.
        if (pedido.Km is { } kmEntrada && _km is not null)
        {
            var registro = await _km.RegistrarAsync(veiculo, kmEntrada, MileageSource.CheckIn, pedido.AtorId,
                correcao: pedido.CorrigirKm, motivoCorrecao: "Entrada da OS", osId: os.Id, ct: ct);
            if (!registro.Gravado && registro.Aviso is not null) avisos.Add(registro.Aviso);
        }
        else if (pedido.Km is { } kmSolto)
        {
            veiculo.CurrentMileage = Math.Max(veiculo.CurrentMileage, kmSolto);
            veiculo.MileageUpdatedAt = DateTime.UtcNow;
        }

        if (!criada)
            _log.Log(os.TenantId, pedido.AtorId, pedido.AtorNome ?? AtorPadrao(pedido.AtorId), OsEventKeys.EntidadeOs, os.Id,
                "os.recebida", new { numero = os.Number, km = pedido.Km, transicao });
        else
            _log.Log(os.TenantId, pedido.AtorId, pedido.AtorNome ?? AtorPadrao(pedido.AtorId), OsEventKeys.EntidadeOs, os.Id,
                "os.criada", new { numero = os.Number, status = os.Status.ToString(), origem = os.Origin.ToString(), km = pedido.Km, transicao });

        var contexto = await ContextoDeAsync(os, cliente, veiculo, pedido.AtorNome, ct);
        _db.AddEvent(new ServiceOrderCheckedInEvent(contexto, pedido.AtorId));
        if (os.LeadMechanicId is not null)
            _db.AddEvent(new ServiceOrderAssignedEvent(contexto, pedido.AtorId));

        await _uow.CommitAsync(ct);
        return new ResultadoDeEntrada(os, os.CheckInIncomplete, avisos);
    }

    // ───────────────────────── transições ─────────────────────────

    public async Task<ResultadoDeTransicao> AplicarTransicaoAsync(PedidoDeTransicao pedido, CancellationToken ct)
    {
        var os = await _db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == pedido.OsId && o.TenantId == pedido.TenantId, ct);
        if (os is null) return ResultadoDeTransicao.Falha(new OsErro(CodigosDeErro.NaoEncontrado, "OS não encontrada."));

        if (pedido.RowVersion is { } esperada && !RowVersionConfere(os, esperada))
            return ResultadoDeTransicao.Falha(new OsErro(CodigosDeErro.ConflitoEdicao,
                "Esta OS foi alterada por outra pessoa. Recarregue a página e tente de novo."), os);

        var r = await AplicarEmAsync(os, pedido.Para, pedido.Dados, ct);
        if (!r.Ok) return r;

        await _uow.CommitAsync(ct);
        return r;
    }

    public async Task<ResultadoDeTransicao> AplicarEmAsync(ServiceOrder os, ServiceOrderStatus para,
        DadosDaTransicao dados, CancellationToken ct)
    {
        var de = os.Status;
        var fatos = await FatosAsync(os, ct);
        fatos = fatos with
        {
            TemMotivo = !string.IsNullOrWhiteSpace(dados.Motivo) || !string.IsNullOrWhiteSpace(dados.Justificativa),
            KmSaida = dados.KmSaida ?? fatos.KmSaida,
            CorrecaoDeKmAutorizada = dados.CorrigirKm || fatos.CorrecaoDeKmAutorizada,
            StatusAnterior = dados.AlvoDaReversao ?? fatos.StatusAnterior,
        };
        if (dados.FatosExtra is not null) fatos = dados.FatosExtra(fatos);

        var veredicto = ServiceOrderStateMachine.Avaliar(de, para, dados.Papel, fatos, dados.AtorPublico);
        if (!veredicto.Permitida) return ResultadoDeTransicao.Falha(ErroDeVeredicto(veredicto, null), os);

        var t = veredicto.Transicao!;
        var alvo = veredicto.Alvo!.Value;
        var agora = DateTime.UtcNow;
        var motivoTexto = string.IsNullOrWhiteSpace(dados.Justificativa) ? dados.Motivo : dados.Justificativa;

        // ── efeitos colaterais de DOMINIO §3 que pertencem ao próprio agregado ──
        switch (t.Codigo)
        {
            case "T04" or "T02":
                if (dados.AppointmentId is not null) os.AppointmentId = dados.AppointmentId;
                break;

            case "T05" or "T07":
                if (dados.AppointmentId is not null) os.AppointmentId = dados.AppointmentId;
                os.CheckedInAt ??= agora;
                os.CheckInIncomplete = true;
                break;

            case "T06" or "T08" or "T12" or "T14" or "T18" or "T21" or "T24" or "T25b":
                os.CancelledAt = agora;
                os.CancelReason = Corta(Rotulo(dados.Motivo, motivoTexto), 200);
                break;

            case "T17" or "T23":
                os.ReadyAt = agora;
                break;

            case "T26":
                os.DeliveredAt = agora;
                break;

            case "T27" or "T28":
                // Retrabalho/reabertura: a OS volta a andar, mas ReadyAt/DeliveredAt ficam no histórico.
                os.ReadyAt = null;
                break;

            case "T29":
                os.CancelledAt = null;
                os.CancelReason = null;
                break;
        }

        os.Status = alvo;
        os.LastStatusChangeAt = agora;

        var historico = RegistrarHistorico(os, de, alvo, dados.AtorId, dados.AtorNome, motivoTexto);

        var destaque = t.Codigo is "T28" or "T29";
        _log.Log(os.TenantId, dados.AtorId, dados.AtorNome ?? AtorPadrao(dados.AtorId), OsEventKeys.EntidadeOs, os.Id,
            "os.transicao",
            new { transicao = t.Codigo, de = de.ToString(), para = alvo.ToString(), motivo = dados.Motivo, justificativa = dados.Justificativa },
            highlight: destaque);

        var eventos = await PublicarEventosAsync(os, t, de, dados, ct);
        return new ResultadoDeTransicao(true, os, t, historico.Id, eventos);
    }

    /// <summary>
    /// Publica os eventos <c>service_order.*</c> da transição (os <c>quote.*</c>, <c>appointment.*</c>,
    /// <c>survey.*</c>, <c>post_delivery.*</c> e <c>payment.*</c> são dos módulos donos). Devolve as
    /// chaves publicadas, que a API espelha em <c>eventos</c> (API §7).
    /// </summary>
    private async Task<IReadOnlyList<string>> PublicarEventosAsync(ServiceOrder os,
        ServiceOrderStateMachine.Transicao t, ServiceOrderStatus de, DadosDaTransicao dados, CancellationToken ct)
    {
        var chaves = t.EventosDoModulo.ToList();
        if (chaves.Count == 0) return [];

        var contexto = await ContextoAsync(os.TenantId, os.Id, ct);
        if (contexto is null) return [];
        contexto = contexto with { UsuarioNome = dados.AtorNome ?? contexto.UsuarioNome };

        var publicados = new List<string>();
        foreach (var chave in chaves)
        {
            IDomainEvent? evento = chave switch
            {
                OsEventKeys.CheckedIn => new ServiceOrderCheckedInEvent(contexto, dados.AtorId),
                OsEventKeys.ContactOpened => new ServiceOrderContactOpenedEvent(contexto, dados.AtorId),
                OsEventKeys.DiagnosisDone => new ServiceOrderDiagnosisDoneEvent(contexto, dados.AtorId),
                OsEventKeys.InProgress => new ServiceOrderInProgressEvent(contexto, dados.AtorId),
                OsEventKeys.WaitingParts => new ServiceOrderWaitingPartsEvent(contexto, dados.AtorId, dados.PecaNome),
                OsEventKeys.PartsReceived => new ServiceOrderPartsReceivedEvent(contexto, dados.AtorId, dados.PecaNome),
                OsEventKeys.Ready => new ServiceOrderReadyEvent(contexto, dados.AtorId),
                OsEventKeys.Delivered => new ServiceOrderDeliveredEvent(contexto, dados.AtorId),
                OsEventKeys.Reopened => new ServiceOrderReopenedEvent(contexto, dados.AtorId,
                    dados.Justificativa ?? dados.Motivo ?? "sem justificativa"),
                OsEventKeys.Cancelled => new ServiceOrderCancelledEvent(contexto, dados.AtorId,
                    Rotulo(dados.Motivo, dados.Justificativa) ?? "cancelada",
                    // NOTIFICACOES §3: o cliente só é avisado se já tinha check-in ou orçamento — em
                    // Contato/Agendado ele nem sabia que a OS existia.
                    avisarCliente: de is not (ServiceOrderStatus.Contact or ServiceOrderStatus.Scheduled)),
                OsEventKeys.Assigned => new ServiceOrderAssignedEvent(contexto, dados.AtorId),
                _ => null,
            };
            if (evento is null) continue;
            _db.AddEvent(evento);
            publicados.Add(chave);
        }
        return publicados;
    }

    // ───────────────────────── mudanças auditadas que não são transição ─────────────────────────

    public async Task<ResultadoDeTransicao> AtribuirAsync(Guid tenantId, Guid osId, Guid? mecanicoId, Guid? baiaId,
        Guid? atorId, string? atorNome, uint? rowVersion, CancellationToken ct)
    {
        var os = await _db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return ResultadoDeTransicao.Falha(new OsErro(CodigosDeErro.NaoEncontrado, "OS não encontrada."));
        if (rowVersion is { } esperada && !RowVersionConfere(os, esperada))
            return ResultadoDeTransicao.Falha(new OsErro(CodigosDeErro.ConflitoEdicao,
                "Esta OS foi alterada por outra pessoa. Recarregue a página e tente de novo."), os);

        if (mecanicoId is { } novo)
        {
            var existe = await _db.AppUsers.AnyAsync(u => u.Id == novo && u.TenantId == tenantId && u.IsActive, ct);
            if (!existe) return ResultadoDeTransicao.Falha(new OsErro(CodigosDeErro.NaoEncontrado,
                "Mecânico não encontrado ou inativo."), os);
        }

        var anterior = os.LeadMechanicId;
        os.LeadMechanicId = mecanicoId;
        if (baiaId is not null) os.BayId = baiaId;

        _log.Log(os.TenantId, atorId, atorNome ?? AtorPadrao(atorId), OsEventKeys.EntidadeOs, os.Id, "os.atribuida",
            new { de = anterior, para = mecanicoId, baia = baiaId });

        var eventos = new List<string>();
        if (mecanicoId is not null && mecanicoId != anterior)
        {
            var contexto = await ContextoAsync(tenantId, os.Id, ct);
            if (contexto is not null)
            {
                _db.AddEvent(new ServiceOrderAssignedEvent(contexto with { UsuarioNome = atorNome }, atorId));
                eventos.Add(OsEventKeys.Assigned);
            }
        }

        await _uow.CommitAsync(ct);
        return new ResultadoDeTransicao(true, os, null, null, eventos);
    }

    public async Task<ResultadoDeTransicao> AlterarPrazoAsync(Guid tenantId, Guid osId, DateTime prazo, string motivo,
        Guid? atorId, string? atorNome, uint? rowVersion, CancellationToken ct)
    {
        var os = await _db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return ResultadoDeTransicao.Falha(new OsErro(CodigosDeErro.NaoEncontrado, "OS não encontrada."));
        if (rowVersion is { } esperada && !RowVersionConfere(os, esperada))
            return ResultadoDeTransicao.Falha(new OsErro(CodigosDeErro.ConflitoEdicao,
                "Esta OS foi alterada por outra pessoa. Recarregue a página e tente de novo."), os);
        if (string.IsNullOrWhiteSpace(motivo))
            return ResultadoDeTransicao.Falha(new OsErro(CodigosDeErro.Validacao,
                "Informe o motivo da mudança de prazo — o cliente é avisado."), os);
        if (!os.EstaAberta)
            return ResultadoDeTransicao.Falha(new OsErro(CodigosDeErro.TransicaoInvalida,
                "Esta OS está fechada: não há prazo a alterar."), os);

        var anterior = os.PromisedAt;
        os.PromisedAt = prazo;

        _log.Log(os.TenantId, atorId, atorNome ?? AtorPadrao(atorId), OsEventKeys.EntidadeOs, os.Id, "os.prazo_alterado",
            new { de = anterior, para = prazo, motivo });

        var eventos = new List<string>();
        var contexto = await ContextoAsync(tenantId, os.Id, ct);
        if (contexto is not null)
        {
            _db.AddEvent(new ServiceOrderEtaChangedEvent(contexto with { UsuarioNome = atorNome }, atorId, motivo));
            eventos.Add(OsEventKeys.EtaChanged);
        }

        await _uow.CommitAsync(ct);
        return new ResultadoDeTransicao(true, os, null, null, eventos);
    }

    public async Task<bool> AtualizarPagamentoAsync(Guid tenantId, Guid osId, decimal pagoTotal, PaymentStatus situacao, CancellationToken ct)
    {
        var os = await _db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return false;
        os.PaidTotal = pagoTotal;
        os.PaymentStatus = situacao;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    // ───────────────────────── fatos, contexto e utilitários ─────────────────────────

    /// <summary>Como a pessoa lê o estado de execução de um item (os mesmos textos de `Rotulos`).</summary>
    private static string RotuloDeExecucao(string? codigo) => codigo switch
    {
        "InProgress" => "em andamento",
        "Blocked" => "parado",
        _ => "a fazer",
    };

    public async Task<ServiceOrderStateMachine.Fatos> FatosAsync(ServiceOrder os, CancellationToken ct)
    {
        var settings = await SettingsAsync(os.TenantId, ct);
        var quote = await _ponte.QuoteVigenteAsync(os.TenantId, os.Id, ct);
        var itens = await _ponte.ItensAsync(os.TenantId, os.Id, ct);

        // Sem o módulo `orcamento` integrado não existe pendência de orçamento a cobrar: os gates de
        // T11/T13/T15 ficam neutros em vez de travar a OS por uma tabela que não existe. O mesmo vale
        // para `execucao` em T20/T22/T25 (pedido de peça).
        var orcamentoDisponivel = _ponte.OrcamentoDisponivel;

        var aprovados = itens.Where(i => i.Aprovacao == "Approved").ToList();
        // O rótulo em PORTUGUÊS, e não `i.Execucao`: aquilo é o nome do enum (`NotStarted`), que ia
        // cru para o aviso na tela. `Rotulos.Execucao` resolveria, mas vive na camada API e este
        // serviço é de infraestrutura — por isso o mapa curto aqui, com os mesmos textos.
        var emAberto = aprovados
            .Where(i => i.Execucao is not ("Done" or "Skipped"))
            .Select(i => $"{i.Descricao} ({RotuloDeExecucao(i.Execucao)})")
            .ToList();

        var fotosCheckIn = await _db.Attachments.CountAsync(a =>
            a.ServiceOrderId == os.Id && a.Stage == AttachmentStage.CheckIn &&
            a.Kind == AttachmentKind.Photo && a.DeletedAt == null && a.UploadStatus != UploadStatus.Failed, ct);

        var temFotoDepois = await _db.Attachments.AnyAsync(a =>
            a.ServiceOrderId == os.Id && a.Stage == AttachmentStage.Execution && a.DeletedAt == null, ct);

        var aceiteEntrega = await _db.AcceptanceRecords.AnyAsync(a =>
            a.ServiceOrderId == os.Id && a.Kind == AcceptanceKind.Delivery, ct);

        var checkInCompleto = await _db.CheckInInspections.AnyAsync(i =>
            i.ServiceOrderId == os.Id && i.CompletedAt != null, ct);

        var bloqueantes = await _ponte.PedidosBloqueantesAbertosAsync(os.TenantId, os.Id, ct);
        var pedidosAbertos = await _ponte.PedidosAbertosAsync(os.TenantId, os.Id, ct);
        var execucaoDisponivel = _ponte.ExecucaoDisponivel;
        var itemDeTerceiroAberto = itens.Any(i => i.Tipo == "ThirdParty" && i.Execucao is not ("Done" or "Skipped"));

        var statusAnterior = await StatusAnteriorAsync(os, ct);

        return new ServiceOrderStateMachine.Fatos
        {
            Settings = settings,
            ClienteEVeiculoAtivos = true,
            TemClienteEVeiculo = true,
            TemQueixa = !string.IsNullOrWhiteSpace(os.CustomerComplaint),
            CheckInCompleto = checkInCompleto && !os.CheckInIncomplete,
            FotosDeCheckIn = fotosCheckIn,
            TemOrcamentoAberto = !orcamentoDisponivel || quote is not null,
            ItensNoOrcamento = orcamentoDisponivel ? itens.Count : 1,
            ItensAprovados = orcamentoDisponivel ? aprovados.Count : 1,
            ItemDeSegurancaRecusadoSemConfirmar = itens.Any(i =>
                i.Urgencia == "Safety" && i.Aprovacao == "Rejected" && !i.SegurancaRecusadaConfirmada),
            OrcamentoRecusadoOuExpirado = quote is null || quote.Status is "Rejected" or "Expired",
            EstimativaPreAprovada = !orcamentoDisponivel || (quote is { IsEstimate: true } && aprovados.Count > 0),
            ItensAprovadosEmAberto = emAberto,
            RoundPendenteSemDecisao = os.HasPendingQuote,
            ChecklistObrigatorioCompleto = await _ponte.ChecklistObrigatorioCompletoAsync(os.TenantId, os.Id, ct),
            TemFotoDepois = temFotoDepois,
            TemPendenciaDePeca = !execucaoDisponivel || bloqueantes > 0 || pedidosAbertos > 0 || itemDeTerceiroAberto,
            PecasResolvidas = bloqueantes == 0,
            KmEntrada = os.MileageIn,
            KmSaida = os.MileageOut,
            TemAceiteDeEntrega = aceiteEntrega,
            PagamentoEmOrdem = PagamentoEmOrdem(os, settings),
            EntregueEm = os.DeliveredAt,
            CanceladaEm = os.CancelledAt,
            StatusAnterior = statusAnterior,
            Agora = DateTime.UtcNow,
        };
    }

    /// <summary>RN-26: sem Financeiro o pagamento é informativo; com ele exige quitação ou "pagar depois".</summary>
    private static bool PagamentoEmOrdem(ServiceOrder os, TenantSettings settings) =>
        !settings.FinanceEnabled
        || os.PaymentStatus is PaymentStatus.Paid or PaymentStatus.Later or PaymentStatus.NotApplicable
        || os.PaidTotal >= os.Total;

    public async Task<IReadOnlyList<ServiceOrderStatus>> TransicoesPermitidasAsync(ServiceOrder os, UserRole? papel, CancellationToken ct)
    {
        var settings = await SettingsAsync(os.TenantId, ct);
        var anterior = os.Status == ServiceOrderStatus.Cancelled ? await StatusAnteriorAsync(os, ct) : null;
        return ServiceOrderStateMachine.TransicoesPermitidas(os.Status, papel, settings, anterior);
    }

    public async Task<OsContexto?> ContextoAsync(Guid tenantId, Guid osId, CancellationToken ct)
    {
        var os = await _db.ServiceOrders.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return null;

        var cliente = await _db.Customers.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == os.CustomerId && c.TenantId == tenantId, ct);
        var veiculo = await _db.Vehicles.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == os.VehicleId && v.TenantId == tenantId, ct);

        return await ContextoDeAsync(os, cliente, veiculo, null, ct);
    }

    /// <summary>Monta o contexto de evento com o que já está carregado (evita reler cliente/veículo).</summary>
    private async Task<OsContexto> ContextoDeAsync(ServiceOrder os, Customer? cliente, Vehicle? veiculo,
        string? usuarioNome, CancellationToken ct)
    {
        string? mecanicoNome = null;
        Guid? auxiliarId = null;
        if (os.LeadMechanicId is { } mecanicoId)
            mecanicoNome = await _db.AppUsers.IgnoreQueryFilters().AsNoTracking()
                .Where(u => u.Id == mecanicoId).Select(u => u.Name).FirstOrDefaultAsync(ct);

        return new OsContexto(
            TenantId: os.TenantId,
            ServiceOrderId: os.Id,
            CustomerId: os.CustomerId,
            Numero: os.Number,
            Status: os.Status,
            StatusRotulo: RotuloDeStatus(os.Status),
            ClienteNome: cliente?.Name ?? "Cliente",
            ClientePrimeiroNome: cliente?.PrimeiroNome ?? "Cliente",
            VeiculoModelo: string.IsNullOrWhiteSpace(veiculo?.ModelFamily) ? veiculo?.Model ?? "veículo" : veiculo!.ModelFamily,
            VeiculoMarca: veiculo?.Brand,
            VeiculoVersao: veiculo?.Model,
            VeiculoAno: veiculo?.ModelYear,
            VeiculoPlaca: veiculo?.PlacaFormatada,
            VeiculoPlacaParcial: PlacaParcial(veiculo?.PlacaFormatada),
            VeiculoKm: veiculo?.CurrentMileage,
            Queixa: os.CustomerComplaint,
            Total: os.Total,
            Saldo: os.Saldo,
            Previsao: DataHoraPtBr(os.PromisedAt),
            Prazo: DataHoraPtBr(os.PromisedAt),
            LinkPublico: _links.Acompanhamento(os),
            MecanicoNome: mecanicoNome,
            MecanicoId: os.LeadMechanicId,
            AuxiliarId: auxiliarId,
            AgenteId: os.AssignedAgentId,
            FilaPapel: os.QueueRole,
            UsuarioNome: usuarioNome,
            OrigemRadar: os.Origin == ServiceOrderOrigin.Radar);
    }

    /// <summary>Último status antes do atual, lido do histórico (alvo de T29).</summary>
    private async Task<ServiceOrderStatus?> StatusAnteriorAsync(ServiceOrder os, CancellationToken ct) =>
        await _db.ServiceOrderStatusHistory.AsNoTracking()
            .Where(h => h.ServiceOrderId == os.Id && h.ToStatus == os.Status && h.FromStatus != null)
            .OrderByDescending(h => h.At)
            .Select(h => h.FromStatus)
            .FirstOrDefaultAsync(ct);

    private ServiceOrderStatusHistory RegistrarHistorico(ServiceOrder os, ServiceOrderStatus? de, ServiceOrderStatus para,
        Guid? atorId, string? atorNome, string? nota)
    {
        var h = new ServiceOrderStatusHistory
        {
            TenantId = os.TenantId,
            ServiceOrderId = os.Id,
            FromStatus = de,
            ToStatus = para,
            ActorId = atorId,
            ActorName = Corta(atorNome ?? AtorPadrao(atorId), 120)!,
            Note = Corta(nota, 300),
            At = DateTime.UtcNow,
        };
        _db.ServiceOrderStatusHistory.Add(h);
        return h;
    }

    private async Task<(Customer? Cliente, Vehicle? Veiculo, OsErro? Erro)> ClienteEVeiculoAsync(
        Guid tenantId, Guid clienteId, Guid veiculoId, CancellationToken ct)
    {
        var cliente = await _db.Customers.FirstOrDefaultAsync(c => c.Id == clienteId && c.TenantId == tenantId, ct);
        if (cliente is null)
            return (null, null, new OsErro(CodigosDeErro.NaoEncontrado, "Cliente não encontrado."));

        var veiculo = await _db.Vehicles.FirstOrDefaultAsync(v => v.Id == veiculoId && v.TenantId == tenantId, ct);
        if (veiculo is null)
            return (null, null, new OsErro(CodigosDeErro.NaoEncontrado, "Veículo não encontrado."));

        if (veiculo.CustomerId != cliente.Id)
            return (null, null, new OsErro(CodigosDeErro.Validacao,
                "Este veículo é de outro cliente. Transfira o veículo antes de abrir a OS."));

        return (cliente, veiculo, null);
    }

    /// <summary>OS do veículo que não está entregue nem cancelada (conflito <c>os_aberta_para_veiculo</c>).</summary>
    public Task<ServiceOrder?> OsAbertaDoVeiculoAsync(Guid tenantId, Guid veiculoId, CancellationToken ct) =>
        _db.ServiceOrders.AsNoTracking()
            .Where(o => o.TenantId == tenantId && o.VehicleId == veiculoId
                        && o.Status != ServiceOrderStatus.Delivered && o.Status != ServiceOrderStatus.Cancelled)
            .OrderByDescending(o => o.CreatedAt)
            .FirstOrDefaultAsync(ct);

    private async Task<TenantSettings> SettingsAsync(Guid tenantId, CancellationToken ct) =>
        await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct)
        ?? new TenantSettings { TenantId = tenantId };

    /// <summary>
    /// <c>xmin</c> atual da OS. Só existe no PostgreSQL: nos testes em SQLite devolve <c>null</c> e a
    /// checagem de concorrência é ignorada (a mesma convenção do <c>ComXmin()</c>).
    /// </summary>
    public uint? RowVersion(ServiceOrder os)
    {
        if (!_db.Database.IsNpgsql()) return null;
        try { return _db.Entry(os).Property<uint>("xmin").CurrentValue; }
        catch (InvalidOperationException) { return null; }
    }

    private bool RowVersionConfere(ServiceOrder os, uint esperada)
    {
        var atual = RowVersion(os);
        return atual is null || atual == esperada;
    }

    private static OsErro ErroDeVeredicto(ServiceOrderStateMachine.Resultado veredicto, ServiceOrder? aberta)
    {
        if (veredicto.SemPermissao)
            return new OsErro(CodigosDeErro.SemPermissao,
                veredicto.FlagFaltante is null
                    ? "Seu papel não pode fazer esta mudança de status."
                    : "Seu papel só pode fazer isso se a oficina liberar essa permissão em Configurações.",
                veredicto.Motivos, SemPermissao: true);

        if (aberta is not null && veredicto.Motivos.Any(m => m.Contains("OS aberta", StringComparison.OrdinalIgnoreCase)))
            return ErroDeOsAberta(aberta);

        var alvo = veredicto.Transicao?.Para is { } p ? Rotulos(p) : "o próximo status";
        return new OsErro(CodigosDeErro.TransicaoInvalida,
            $"A OS não pode ir para {alvo}: {string.Join("; ", veredicto.Motivos)}.", veredicto.Motivos);
    }

    private static OsErro ErroDeOsAberta(ServiceOrder aberta) => new(
        CodigosDeErro.OsAbertaParaVeiculo,
        $"Já existe a OS #{aberta.Number} em {Rotulos(aberta.Status)} para este veículo. " +
        "Abra a OS ou crie outra marcando 'criar mesmo assim'.",
        null, aberta.Id, aberta.Number);

    private static string? Rotulo(string? codigo, string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? codigo : texto;

    private static string? Corta(string? valor, int max)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var limpo = valor.Trim();
        return limpo.Length <= max ? limpo : limpo[..max];
    }

    private static string AtorPadrao(Guid? atorId) => atorId is null ? "Sistema" : "Usuário";

    /// <summary>Placa com um dígito mascarado, para o grupo da oficina (<c>{{veiculo.placaParcial}}</c>).</summary>
    private static string? PlacaParcial(string? placa)
    {
        if (string.IsNullOrWhiteSpace(placa) || placa.Length < 5) return placa;
        var chars = placa.ToCharArray();
        chars[^3] = '*';
        return new string(chars);
    }

    private static string? DataHoraPtBr(DateTime? quando) => quando is null
        ? null
        : quando.Value.ToString("dd/MM/yyyy 'às' HH:mm", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));

    /// <summary>
    /// Rótulo pt-BR do status. Duplica a tabela de <c>MareAuto.API.Common.Rotulos.Status</c> porque a
    /// Infrastructure não referencia a API; as duas listas saem de CONTEXTO §6 e são conferidas por teste.
    /// </summary>
    private static string Rotulos(ServiceOrderStatus status) => RotuloDeStatus(status);

    public static string RotuloDeStatus(ServiceOrderStatus status) => status switch
    {
        ServiceOrderStatus.Contact => "Contato",
        ServiceOrderStatus.Scheduled => "Agendado",
        ServiceOrderStatus.CheckedIn => "Recebido",
        ServiceOrderStatus.Diagnosing => "Em diagnóstico",
        ServiceOrderStatus.QuoteSent => "Orçamento enviado",
        ServiceOrderStatus.Approved => "Aprovado",
        ServiceOrderStatus.InProgress => "Em execução",
        ServiceOrderStatus.WaitingParts => "Aguardando peças",
        ServiceOrderStatus.Ready => "Pronto",
        ServiceOrderStatus.Delivered => "Entregue",
        ServiceOrderStatus.Cancelled => "Cancelado",
        _ => status.ToString(),
    };
}

/// <summary>
/// Códigos de erro usados pelos serviços da OS. São os MESMOS de
/// <c>MareAuto.API.Common.Erros.Codigos</c> (API §24); existem aqui porque a Infrastructure não
/// referencia a API, e os endpoints repassam o código recebido sem reescrever.
/// </summary>
public static class CodigosDeErro
{
    public const string Validacao = "validacao";
    public const string NaoEncontrado = "nao_encontrado";
    public const string SemPermissao = "sem_permissao";
    public const string ConflitoEdicao = "conflito_edicao";
    public const string TransicaoInvalida = "transicao_invalida";
    public const string OsAbertaParaVeiculo = "os_aberta_para_veiculo";
    public const string CheckinIncompleto = "checkin_incompleto";
    public const string FotosMinimas = "fotos_minimas";
    public const string AceiteIncompleto = "aceite_incompleto";
    public const string KmSaidaInvalido = "km_saida_invalido";
    public const string PagamentoPendente = "pagamento_pendente";
    public const string EntregaNaoDisponivel = "entrega_nao_disponivel";
    public const string EntregaJaAssinada = "entrega_ja_assinada";
    public const string LinkInvalido = "link_invalido";
    public const string ArquivoGrande = "arquivo_grande";
}
