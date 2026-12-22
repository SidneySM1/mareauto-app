using System.Text.Json;
using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Domain.ServiceOrders;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Customers;
using MareAuto.Infrastructure.Services.Niveis;
using MareAuto.Infrastructure.Services.ServiceOrders;
using MareAuto.Infrastructure.Services.Storage;
using MareAuto.Infrastructure.Services.Vehicles;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Os;

/// <summary>
/// <c>/api/os</c> (API §7) — o módulo mais usado do sistema. Três regras valem em TODAS as rotas:
/// <list type="number">
///   <item>mudança de status passa pela <see cref="ServiceOrderStateMachine"/> (nenhum endpoint
///   escreve <c>Status</c> na mão); papel sem direito → 403, pré-condição aberta → 409
///   <c>transicao_invalida</c> com os motivos;</item>
///   <item>toda mutação grava <c>ActivityLog</c> e confirma por <c>IUnitOfWork.CommitAsync</c>, que
///   despacha os eventos na MESMA transação;</item>
///   <item><c>rowVersion</c> (o <c>xmin</c>) é exigido nas ações de edição: divergência → 409
///   <c>conflito_edicao</c>.</item>
/// </list>
/// Mecânico e auxiliar têm <c>os.ver</c> no modo "próprio" (REQUISITOS §3): só veem a OS atribuída a
/// eles — o filtro está em <see cref="AplicarRecorteDoPapel"/> e vale na lista, no Kanban e no detalhe.
/// </summary>
public sealed class OsEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var cfg = app.ServiceProvider.GetRequiredService<IConfiguration>();
        var maxMb = cfg.GetValue("Storage:MaxUploadMb", 10);

        var g = app.MapGroup("/api/os").WithTags("OS").RequireAuthorization()
            .RequireRateLimiting(LimiteDeRequisicoes.Api);

        g.MapGet("", Listar);
        g.MapGet("/kanban", Kanban);
        g.MapGet("/{id:guid}", Detalhe);

        g.MapPost("/entrada", NovaEntrada);
        g.MapPost("/contato", NovoContato);
        g.MapPut("/{id:guid}", Atualizar);

        g.MapPost("/{id:guid}/transicao", Transicao);
        g.MapPost("/{id:guid}/atribuir", Atribuir);
        g.MapPost("/{id:guid}/prazo", Prazo);
        g.MapPost("/{id:guid}/liberar-sem-servico", LiberarSemServico);

        g.MapGet("/{id:guid}/checkin", ObterCheckIn);
        g.MapPut("/{id:guid}/checkin", SalvarCheckIn);
        g.MapPost("/{id:guid}/checkin/aceite", AceiteDeCheckIn);

        g.MapPost("/{id:guid}/diagnostico", SalvarDiagnostico);

        g.MapGet("/{id:guid}/notas", ListarNotas);
        g.MapPost("/{id:guid}/notas", CriarNota);

        g.MapGet("/{id:guid}/contatos", ListarContatos);
        g.MapPost("/{id:guid}/contatos", CriarContato);

        g.MapGet("/{id:guid}/timeline", Timeline);

        g.MapPost("/{id:guid}/anexos", EnviarAnexo)
            .RequireRateLimiting(LimiteDeRequisicoes.Upload)
            .WithMetadata(new RequestSizeLimitAttribute((maxMb + 2) * 1024L * 1024L))
            .DisableAntiforgery();
        g.MapPost("/{id:guid}/anexos/pendentes", ReservarAnexos);
        g.MapPut("/{id:guid}/anexos/{anexoId:guid}", AtualizarAnexo)
            .RequireRateLimiting(LimiteDeRequisicoes.Upload)
            .WithMetadata(new RequestSizeLimitAttribute((maxMb + 2) * 1024L * 1024L))
            .DisableAntiforgery();
        g.MapDelete("/{id:guid}/anexos/{anexoId:guid}", RemoverAnexo);

        g.MapGet("/{id:guid}/entrega", PreConferenciaDaEntrega);
        g.MapPost("/{id:guid}/entrega", Entregar);
        g.MapPost("/{id:guid}/entrega/cancelar-assinatura", CancelarAssinatura);

        g.MapPost("/{id:guid}/garantia/abrir", AbrirGarantia);
        g.MapGet("/{id:guid}/imprimir", Imprimir);
        g.MapPost("/{id:guid}/link/rotacionar", RotacionarLink);
        g.MapPost("/{id:guid}/mensagem", EnviarMensagem);
    }

    // ═════════════════════════════ lista e kanban ═════════════════════════════

    private static async Task<IResult> Listar(AppDbContext db, ITierReader selos, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Ver) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);
        var p = Paginacao.Ler(ctx.Request);

        var consulta = db.ServiceOrders.AsNoTracking().AsQueryable();
        consulta = AplicarRecorteDoPapel(consulta, ctx);
        consulta = AplicarFiltros(consulta, ctx);

        var total = await consulta.CountAsync(ct);
        var ordenada = p.CampoOrdenacao switch
        {
            "numero" => p.Descendente ? consulta.OrderByDescending(o => o.Number) : consulta.OrderBy(o => o.Number),
            "prazo" => p.Descendente ? consulta.OrderByDescending(o => o.PromisedAt) : consulta.OrderBy(o => o.PromisedAt),
            "status" => p.Descendente ? consulta.OrderByDescending(o => o.Status) : consulta.OrderBy(o => o.Status),
            "atualizadoEm" => p.Descendente ? consulta.OrderByDescending(o => o.LastStatusChangeAt) : consulta.OrderBy(o => o.LastStatusChangeAt),
            // Padrão: cliente esperando primeiro, depois prioridade, depois a mais antiga sem mexer.
            _ => consulta.OrderByDescending(o => o.CustomerWaiting).ThenByDescending(o => o.Priority)
                         .ThenBy(o => o.LastStatusChangeAt),
        };

        var itens = await ordenada.Aplicar(p).ToListAsync(ct);
        var resumos = await ResumosAsync(db, tenantId, itens, ctx, ct, selos);
        return Results.Ok(Paginacao.Montar(resumos, total, p));
    }

    private static async Task<IResult> Kanban(AppDbContext db, ITierReader selos, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Ver) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var consulta = AplicarRecorteDoPapel(db.ServiceOrders.AsNoTracking().AsQueryable(), ctx);
        consulta = AplicarFiltros(consulta, ctx, ignorarStatus: true);

        var abertos = ServiceOrderStateMachine.Abertos.ToList();
        var fechadas = ctx.Request.Query["fechadas"].FirstOrDefault() == "true";
        var statusDaVez = fechadas ? ServiceOrderStateMachine.Finais.ToList() : abertos;

        var todas = await consulta.Where(o => statusDaVez.Contains(o.Status)).ToListAsync(ct);

        var colunas = new List<ColunaDoKanban>();
        foreach (var status in statusDaVez)
        {
            var doStatus = todas.Where(o => o.Status == status)
                .OrderByDescending(o => o.CustomerWaiting).ThenByDescending(o => o.Priority)
                .ThenBy(o => o.LastStatusChangeAt)
                .ToList();
            // Até 50 por coluna (API §7): coluna com 300 OS trava o navegador, não ajuda ninguém.
            var resumos = await ResumosAsync(db, tenantId, doStatus.Take(50).ToList(), ctx, ct, selos);
            colunas.Add(new ColunaDoKanban(status, Rotulos.Status(status), doStatus.Count, resumos));
        }

        return Results.Ok(new KanbanResposta(colunas));
    }

    // ═════════════════════════════ detalhe ═════════════════════════════

    private static async Task<IResult> Detalhe(Guid id, AppDbContext db, IServiceOrderService servico, OsLinks links,
        OsBridge ponte, AttachmentService anexos, ITierReader selos, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Ver) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var os = await db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == id && o.TenantId == tenantId, ct);
        if (os is null) return Erros.NotFound("OS não encontrada.");
        if (!PodeVerEstaOs(os, ctx)) return Erros.Forbidden();

        var cliente = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == os.CustomerId, ct);
        var veiculo = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.Id == os.VehicleId, ct);
        var mecanico = os.LeadMechanicId is null
            ? null
            : await db.AppUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Id == os.LeadMechanicId, ct);

        var inspecao = await db.CheckInInspections.AsNoTracking().FirstOrDefaultAsync(i => i.ServiceOrderId == id, ct);
        var avarias = inspecao is null
            ? []
            : await db.VehicleDamages.AsNoTracking().Where(d => d.InspectionId == inspecao.Id).ToListAsync(ct);
        var listaDeAnexos = await anexos.DaOsAsync(tenantId, id, ct);
        var aceites = await db.AcceptanceRecords.AsNoTracking()
            .Where(a => a.ServiceOrderId == id).OrderByDescending(a => a.AcceptedAt).ToListAsync(ct);
        var contatos = await db.ContactAttempts.AsNoTracking()
            .Where(c => c.ServiceOrderId == id).OrderByDescending(c => c.CreatedAt).ToListAsync(ct);
        var notas = await db.ServiceOrderNotes.AsNoTracking()
            .Where(n => n.ServiceOrderId == id).OrderByDescending(n => n.CreatedAt).ToListAsync(ct);
        var historico = await db.ServiceOrderStatusHistory.AsNoTracking()
            .Where(h => h.ServiceOrderId == id).OrderByDescending(h => h.At).ToListAsync(ct);
        var garantias = veiculo is null ? [] : await ponte.GarantiasDoVeiculoAsync(tenantId, veiculo.Id, ct);

        var papel = Usuario.Papel(ctx);
        var transicoes = await servico.TransicoesPermitidasAsync(os, papel, ct);
        var fatos = await servico.FatosAsync(os, ct);
        var telefoneCompleto = await PodeVerTelefoneAsync(db, ctx, ct);
        var rowVersion = (servico as ServiceOrderService)?.RowVersion(os);

        // Selo de nível no CABEÇALHO da OS (API §25; NIVEIS §1.5). É UM cliente, então vai pelo
        // `SeloAsync` e traz o nome e a cor que a oficina deu à marca Cliente+.
        var selo = await SelosDeNivel.UmAsync(selos, tenantId, cliente?.Id, ct);

        var detalhe = new OsDetalhe(
            os.Id, os.Number, os.Status, Rotulos.Status(os.Status), os.Origin, Rotulos.OrigemDaOs(os.Origin),
            os.Priority, Rotulos.PrioridadeDaOs(os.Priority), os.CustomerWaiting,
            OsMapas.Cliente(cliente, telefoneCompleto, selo), OsMapas.Veiculo(veiculo), OsMapas.Usuario(mecanico),
            os.BayId, os.AppointmentId, os.RadarSuggestionId, os.QueueRole, os.AssignedAgentId,
            os.WarrantyOfServiceOrderId,
            os.CustomerComplaint, os.Diagnosis, os.DtcCodes, os.InternalNotes,
            os.MileageIn, os.MileageOut, os.FuelLevelIn, os.ItemsLeftInVehicle, os.CheckInIncomplete,
            os.CheckedInAt, os.PromisedAt, os.ReadyAt, os.DeliveredAt, os.CancelledAt, os.CancelReason,
            os.HasPendingQuote, os.CustomerRepliedAt,
            os.Total, os.LaborTotal, os.PartsTotal, os.FeesTotal, os.ThirdPartyTotal, os.DiscountTotal,
            os.PaidTotal, os.Saldo, os.PaymentStatus, Rotulos.SituacaoDePagamento(os.PaymentStatus),
            OsMapas.Fiscal(os),
            inspecao is null
                ? null
                : new CheckInDaOs(inspecao.Id, inspecao.Mileage, inspecao.FuelLevel, os.ItemsLeftInVehicle,
                    inspecao.GeneralNotes, inspecao.CustomerPresent, inspecao.CompletedAt is not null,
                    inspecao.CompletedAt, avarias.Select(OsMapas.Avaria).ToList()),
            listaDeAnexos.Select(a => OsMapas.Anexo(a, anexos.Url(a))).ToList(),
            aceites.Select(OsMapas.Aceite).ToList(),
            contatos.Select(OsMapas.Contato).ToList(),
            notas.Select(OsMapas.Nota).ToList(),
            historico.Select(OsMapas.Historico).ToList(),
            garantias.Select(OsMapas.Garantia).ToList(),
            OsMapas.Acoes(os.Status, transicoes, os.CheckInIncomplete),
            transicoes,
            OsMapas.Pendencias(fatos, os.Status),
            links.Acompanhamento(os),
            os.UpdatedAt ?? os.CreatedAt,
            rowVersion);

        return Results.Ok(detalhe);
    }

    // ═════════════════════════════ criação ═════════════════════════════

    private static async Task<IResult> NovaEntrada(NovaEntradaRequest req, AppDbContext db, IServiceOrderService servico,
        AttachmentService anexos, OsLinks links, IUnitOfWork uow, IConsentService? consentimentos, HttpContext ctx,
        CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Criar) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);
        var atorId = Usuario.UserId(ctx);
        var atorNome = Usuario.Nome(ctx);
        var papel = Usuario.Papel(ctx);

        if (string.IsNullOrWhiteSpace(req.Queixa))
            return Erros.Validacao(new Dictionary<string, string> { ["queixa"] = "Descreva a queixa do cliente." });

        // ── passo 2: cliente (mínimo nome + telefone, RN-01) ──
        var (cliente, clienteCriado, erroCliente) = await ResolverClienteAsync(db, tenantId, req.Cliente, consentimentos,
            atorId, Usuario.Ip(ctx), ct);
        if (erroCliente is not null) return erroCliente;

        // ── passo 1: veículo ──
        var (veiculo, veiculoCriado, erroVeiculo) = await ResolverVeiculoAsync(db, tenantId, req.Veiculo, cliente!.Id, ct);
        if (erroVeiculo is not null) return erroVeiculo;

        var resultado = await servico.CriarPelaNovaEntradaAsync(new NovaEntrada(
            TenantId: tenantId,
            CustomerId: cliente.Id,
            VehicleId: veiculo!.Id,
            Queixa: req.Queixa,
            Km: req.Km,
            Combustivel: req.Combustivel,
            ClienteAguardando: req.ClienteAguardando,
            Prazo: req.Prazo,
            MecanicoId: req.MecanicoId,
            BaiaId: req.BaiaId,
            Prioridade: req.Prioridade,
            OsContatoId: req.OsContatoId,
            AgendamentoId: req.AgendamentoId,
            OsAgendadaId: req.OsAgendadaId,
            GarantiaOsId: req.GarantiaOsId,
            Origem: req.AgendamentoId is not null ? ServiceOrderOrigin.Appointment : ServiceOrderOrigin.WalkIn,
            BranchId: Usuario.BranchId(ctx),
            AtorId: atorId,
            AtorNome: atorNome,
            AtorPapel: papel,
            CriarMesmoAssim: req.CriarMesmoAssim,
            CorrigirKm: req.CorrigirKm,
            ItensDeixados: req.ItensDeixados,
            ClientePresente: req.ClientePresente), ct);

        if (!resultado.Ok) return Falha(resultado.Erro!);
        var os = resultado.Os!;

        // ── passo 4: fotos ──
        var idsDeAnexos = new List<Guid>();
        foreach (var arquivo in req.Arquivos ?? [])
        {
            var anexo = await VincularArquivoAsync(db, anexos, tenantId, os.Id, arquivo, atorId, ct);
            if (anexo is not null) idsDeAnexos.Add(anexo.Id);
        }

        var pendentes = anexos.ReservarAsync(tenantId, os.Id, req.FotosPendentes, AttachmentStage.CheckIn,
            req.SlotsPendentes, atorId, atorNome);

        // ── passo 5: WhatsApp de recebimento (texto editável pela recepção) ──
        Guid? outboxId = null;
        var statusDaMensagem = "NaoEnviada";
        if (req.EnviarWhatsApp && !string.IsNullOrWhiteSpace(cliente.Phone))
        {
            var tenant = await db.Tenants.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
            var texto = string.IsNullOrWhiteSpace(req.MensagemWhatsApp)
                ? Rotulos.AvisoDeRecebimento(cliente.PrimeiroNome, veiculo.ModelFamily, veiculo.PlacaFormatada,
                    tenant?.NomeExibicao ?? "oficina", links.Acompanhamento(os))
                : req.MensagemWhatsApp!;
            // O evento `service_order.checked_in` já avisa o cliente pelo template; a mensagem editada
            // no passo 5 é AVULSA (texto humano), por isso usa a chave manual (NOTIFICACOES §3).
            // O modelo e o número vão JUNTOS: o template `service_order.manual_message` tem cinco
            // parâmetros, e sem eles o cliente recebe "sobre o seu — (OS —)". Aconteceu de verdade.
            db.AddEvent(new ServiceOrderManualMessageEvent(tenantId, cliente.Id, texto, cliente.Phone, os.Id, atorId,
                veiculoModelo: veiculo.ModelFamily, osNumero: os.Number));
            statusDaMensagem = "Pending";
        }

        // CommitAsync, e não SaveChanges: a mensagem do passo 5 é um evento de domínio e precisa do
        // despacho na mesma transação (NOTIFICACOES §7). Com SaveChanges ela ficaria em
        // PendingEvents e nunca sairia da fila — o cliente não receberia nada.
        await uow.CommitAsync(ct);
        var resumo = await ResumoAsync(db, tenantId, os, ctx, ct, servico);

        return Results.Created($"/api/os/{os.Id}", new NovaEntradaResposta(
            resumo, clienteCriado, veiculoCriado,
            idsDeAnexos, pendentes.Select(a => a.Id).ToList(),
            links.Acompanhamento(os),
            new MensagemDaEntrada(outboxId, statusDaMensagem, null),
            resultado.CheckInIncompleto,
            resultado.Avisos));
    }

    private static async Task<IResult> NovoContato(NovoContatoRequest req, AppDbContext db, IServiceOrderService servico,
        HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Criar) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        if (string.IsNullOrWhiteSpace(req.Queixa))
            return Erros.Validacao(new Dictionary<string, string> { ["queixa"] = "Diga o motivo do contato." });

        var resultado = await servico.CriarEmContatoAsync(new NovaOsEmContato(
            TenantId: tenantId,
            CustomerId: req.ClienteId,
            VehicleId: req.VeiculoId,
            Queixa: req.Queixa,
            Origem: req.SugestaoRadarId is null ? ServiceOrderOrigin.WalkIn : ServiceOrderOrigin.Radar,
            FilaPapel: req.FilaPapel,
            ResponsavelId: req.ResponsavelId ?? Usuario.UserId(ctx),
            RadarSuggestionId: req.SugestaoRadarId,
            BranchId: Usuario.BranchId(ctx),
            AtorId: Usuario.UserId(ctx),
            AtorNome: Usuario.Nome(ctx),
            AtorPapel: Usuario.Papel(ctx),
            CriarMesmoAssim: req.CriarMesmoAssim), ct);

        if (!resultado.Ok) return Falha(resultado.Erro!);
        var resumo = await ResumoAsync(db, tenantId, resultado.Os!, ctx, ct, servico);
        return Results.Created($"/api/os/{resultado.Os!.Id}", resumo);
    }

    // ═════════════════════════════ edição ═════════════════════════════

    private static async Task<IResult> Atualizar(Guid id, AtualizarOsRequest req, AppDbContext db, IUnitOfWork uow,
        IActivityLogger log, IServiceOrderService servico, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Ver) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var os = await db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == id && o.TenantId == tenantId, ct);
        if (os is null) return Erros.NotFound("OS não encontrada.");
        if (!PodeVerEstaOs(os, ctx)) return Erros.Forbidden();

        if (req.RowVersion is { } esperada && servico is ServiceOrderService impl
            && impl.RowVersion(os) is { } atual && atual != esperada)
            return Erros.ConflitoEdicao();

        var mudancas = new Dictionary<string, object?>();

        if (req.Queixa is not null && req.Queixa != os.CustomerComplaint)
        {
            os.CustomerComplaint = req.Queixa.Trim();
            mudancas["queixa"] = os.CustomerComplaint;
        }
        if (req.Prioridade is { } prioridade && prioridade != os.Priority)
        {
            os.Priority = prioridade;
            mudancas["prioridade"] = prioridade.ToString();
        }
        if (req.ClienteAguardando is { } aguardando && aguardando != os.CustomerWaiting)
        {
            os.CustomerWaiting = aguardando;
            mudancas["clienteAguardando"] = aguardando;
        }
        if (req.BaiaId is { } baia && baia != os.BayId)
        {
            os.BayId = baia;
            mudancas["baiaId"] = baia;
        }
        if (req.NotasInternas is not null)
        {
            // Notas internas no agregado são o "bloco de recados" da OS; as notas com autor e
            // visibilidade são ServiceOrderNote (OS-08).
            if (!Permissoes.Pode(ctx, Permissoes.Os.Notas)) return Erros.Forbidden();
            os.InternalNotes = req.NotasInternas;
            mudancas["notasInternas"] = true;
        }
        if (req.ItensDeixados is not null)
        {
            os.ItemsLeftInVehicle = req.ItensDeixados;
            mudancas["itensDeixados"] = req.ItensDeixados;
        }
        if (req.Fiscal is { } fiscal)
        {
            os.FiscalDocumentType = fiscal.Tipo;
            os.FiscalDocumentNumber = fiscal.Numero;
            os.FiscalDocumentIssuedAt = fiscal.EmitidaEm;
            os.FiscalDocumentUrl = fiscal.Url;
            mudancas["fiscal"] = new { fiscal.Tipo, fiscal.Numero };
        }

        if (mudancas.Count == 0)
            return Results.Ok(await ResumoAsync(db, tenantId, os, ctx, ct, servico));

        log.Log(OsEventKeys.EntidadeOs, os.Id, "os.editada", mudancas);
        await uow.CommitAsync(ct);
        return Results.Ok(await ResumoAsync(db, tenantId, os, ctx, ct, servico));
    }

    // ═════════════════════════════ transições ═════════════════════════════

    private static async Task<IResult> Transicao(Guid id, TransicaoRequest req, AppDbContext db,
        IServiceOrderService servico, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Ver) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);
        var papel = Usuario.Papel(ctx);

        // Permissões específicas de REQUISITOS §3 que a máquina de estados não conhece pelo papel só.
        if (req.Para == ServiceOrderStatus.Cancelled && Permissoes.Exigir(ctx, Permissoes.Os.Cancelar) is { } e1) return e1;
        if (req.Para == ServiceOrderStatus.Delivered && Permissoes.Exigir(ctx, Permissoes.Os.Entregar) is { } e2) return e2;

        var os = await db.ServiceOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id && o.TenantId == tenantId, ct);
        if (os is null) return Erros.NotFound("OS não encontrada.");
        if (!PodeVerEstaOs(os, ctx)) return Erros.Forbidden();

        if (os.Status == ServiceOrderStatus.Delivered && req.Para == ServiceOrderStatus.InProgress
            && Permissoes.Exigir(ctx, Permissoes.Os.Reabrir) is { } e3) return e3;
        if (os.Status == ServiceOrderStatus.Cancelled
            && Permissoes.Exigir(ctx, Permissoes.Os.DesfazerCancelamento) is { } e4) return e4;

        // Entrega tem efeitos próprios: o caminho é POST /entrega, não a transição crua.
        if (req.Para == ServiceOrderStatus.Delivered)
            return Erros.BadRequest("Para entregar use POST /api/os/{id}/entrega, que grava o termo e o km de saída.",
                Erros.Codigos.Validacao);

        var resultado = await servico.AplicarTransicaoAsync(new PedidoDeTransicao(
            TenantId: tenantId,
            OsId: id,
            Para: req.Para,
            Dados: new DadosDaTransicao(
                Papel: papel,
                AtorId: Usuario.UserId(ctx),
                AtorNome: Usuario.Nome(ctx),
                Motivo: req.Motivo,
                Justificativa: req.Justificativa,
                AppointmentId: req.AgendamentoId,
                PecaNome: req.PecaNome,
                KmSaida: req.KmSaida,
                CorrigirKm: req.CorrigirKm),
            RowVersion: req.RowVersion), ct);

        if (!resultado.Ok) return Falha(resultado.Erro!);

        var resumo = await ResumoAsync(db, tenantId, resultado.Os!, ctx, ct, servico);
        return Results.Ok(new TransicaoResposta(resumo, resultado.HistoricoId, resultado.Eventos,
            resultado.Transicao?.Codigo));
    }

    private static async Task<IResult> Atribuir(Guid id, AtribuirRequest req, AppDbContext db,
        IServiceOrderService servico, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Atribuir) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var resultado = await servico.AtribuirAsync(tenantId, id, req.MecanicoId, req.BaiaId,
            Usuario.UserId(ctx), Usuario.Nome(ctx), req.RowVersion, ct);
        if (!resultado.Ok) return Falha(resultado.Erro!);

        var resumo = await ResumoAsync(db, tenantId, resultado.Os!, ctx, ct, servico);
        return Results.Ok(new TransicaoResposta(resumo, null, resultado.Eventos, null));
    }

    private static async Task<IResult> Prazo(Guid id, PrazoRequest req, AppDbContext db, IServiceOrderService servico,
        HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.AlterarPrazo) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var resultado = await servico.AlterarPrazoAsync(tenantId, id, req.Prazo, req.Motivo,
            Usuario.UserId(ctx), Usuario.Nome(ctx), req.RowVersion, ct);
        if (!resultado.Ok) return Falha(resultado.Erro!);

        var resumo = await ResumoAsync(db, tenantId, resultado.Os!, ctx, ct, servico);
        return Results.Ok(new TransicaoResposta(resumo, null, resultado.Eventos, null));
    }

    /// <summary>T17 — "Liberar sem serviço": orçamento recusado e o carro precisa sair do pátio.</summary>
    private static async Task<IResult> LiberarSemServico(Guid id, LiberarSemServicoRequest? req, AppDbContext db,
        IServiceOrderService servico, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.LiberarSemServico) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var resultado = await servico.AplicarTransicaoAsync(new PedidoDeTransicao(
            TenantId: tenantId,
            OsId: id,
            Para: ServiceOrderStatus.Ready,
            Dados: new DadosDaTransicao(Usuario.Papel(ctx), Usuario.UserId(ctx), Usuario.Nome(ctx),
                Motivo: "liberado_sem_servico", Justificativa: req?.Justificativa),
            RowVersion: req?.RowVersion), ct);

        if (!resultado.Ok) return Falha(resultado.Erro!);
        var resumo = await ResumoAsync(db, tenantId, resultado.Os!, ctx, ct, servico);
        return Results.Ok(new TransicaoResposta(resumo, resultado.HistoricoId, resultado.Eventos, "T17"));
    }

    // ═════════════════════════════ check-in ═════════════════════════════

    private static async Task<IResult> ObterCheckIn(Guid id, CheckInService checkin, AttachmentService anexos,
        HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Checkin) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var atual = await checkin.ObterAsync(tenantId, id, ct);
        if (atual is null) return Erros.NotFound("OS não encontrada.");

        return Results.Ok(new CheckInResposta(
            new CheckInDaOs(atual.InspecaoId, atual.Km, atual.Combustivel, atual.ItensDeixados, atual.Observacoes,
                atual.ClientePresente, atual.Concluido, atual.ConcluidoEm, atual.Avarias.Select(OsMapas.Avaria).ToList()),
            atual.Fotos.Select(a => OsMapas.Anexo(a, anexos.Url(a))).ToList(),
            atual.Aceite is null ? null : OsMapas.Aceite(atual.Aceite),
            atual.TermoTexto,
            atual.FotosMinimas,
            atual.ExigeFotos,
            atual.ExigeCheckInCompleto,
            VehicleDamage.Zonas,
            []));
    }

    private static async Task<IResult> SalvarCheckIn(Guid id, CheckInRequest req, CheckInService checkin,
        AttachmentService anexos, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Checkin) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var (_, avisos, falha) = await checkin.SalvarAsync(new CheckInService.PedidoDeCheckIn(
            TenantId: tenantId,
            OsId: id,
            Km: req.Km,
            Combustivel: req.Combustivel,
            ItensDeixados: req.ItensDeixados,
            Observacoes: req.Observacoes,
            ClientePresente: req.ClientePresente,
            Avarias: req.Avarias?.Select(a => new CheckInService.AvariaInformada(
                a.Zona, a.Tipo, a.Severidade, a.Descricao, a.PreExistente, a.AnexoId)).ToList(),
            Concluir: req.Concluir,
            CorrigirKm: req.CorrigirKm,
            AtorId: Usuario.UserId(ctx),
            AtorNome: Usuario.Nome(ctx)), ct);

        if (falha is not null) return Falha(falha);

        var atual = await checkin.ObterAsync(tenantId, id, ct);
        if (atual is null) return Erros.NotFound("OS não encontrada.");

        return Results.Ok(new CheckInResposta(
            new CheckInDaOs(atual.InspecaoId, atual.Km, atual.Combustivel, atual.ItensDeixados, atual.Observacoes,
                atual.ClientePresente, atual.Concluido, atual.ConcluidoEm, atual.Avarias.Select(OsMapas.Avaria).ToList()),
            atual.Fotos.Select(a => OsMapas.Anexo(a, anexos.Url(a))).ToList(),
            atual.Aceite is null ? null : OsMapas.Aceite(atual.Aceite),
            atual.TermoTexto, atual.FotosMinimas, atual.ExigeFotos, atual.ExigeCheckInCompleto,
            VehicleDamage.Zonas, avisos));
    }

    private static async Task<IResult> AceiteDeCheckIn(Guid id, CheckInAceiteRequest req, CheckInService checkin,
        HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Checkin) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var (aceite, falha) = await checkin.RegistrarAceiteAsync(tenantId, id, req.NomeAssinante, req.AssinaturaBase64,
            req.ConsentimentoMarketing, req.Metodo, req.Documento, req.Vinculo, Usuario.UserId(ctx),
            Usuario.Ip(ctx), ctx.Request.Headers.UserAgent.ToString(), Usuario.UserId(ctx), Usuario.Nome(ctx), ct);

        if (falha is not null) return Falha(falha);
        return Results.Ok(OsMapas.Aceite(aceite!));
    }

    // ═════════════════════════════ diagnóstico ═════════════════════════════

    private static async Task<IResult> SalvarDiagnostico(Guid id, DiagnosticoRequest req, AppDbContext db,
        IUnitOfWork uow, IActivityLogger log, IServiceOrderService servico, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Diagnosticar) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var os = await db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == id && o.TenantId == tenantId, ct);
        if (os is null) return Erros.NotFound("OS não encontrada.");
        if (!PodeVerEstaOs(os, ctx)) return Erros.Forbidden();
        if (string.IsNullOrWhiteSpace(req.Texto))
            return Erros.Validacao(new Dictionary<string, string> { ["texto"] = "Escreva o diagnóstico." });

        os.Diagnosis = req.Texto.Trim();
        os.DtcCodes = req.Dtc is { Length: > 0 } ? req.Dtc : os.DtcCodes;
        if (!string.IsNullOrWhiteSpace(req.DiagnosticoJson)) os.DiagnosisJson = req.DiagnosticoJson;

        log.Log(OsEventKeys.EntidadeOs, os.Id, "os.diagnostico", new { dtc = os.DtcCodes, tamanho = os.Diagnosis.Length });

        // NOTIFICACOES §3: `service_order.diagnosis_done` sai ao salvar o diagnóstico (e também em T13).
        var contexto = await servico.ContextoAsync(tenantId, os.Id, ct);
        if (contexto is not null)
            db.AddEvent(new ServiceOrderDiagnosisDoneEvent(contexto with { UsuarioNome = Usuario.Nome(ctx) }, Usuario.UserId(ctx)));

        await uow.CommitAsync(ct);
        return Results.Ok(await ResumoAsync(db, tenantId, os, ctx, ct, servico));
    }

    // ═════════════════════════════ notas e contatos ═════════════════════════════

    private static async Task<IResult> ListarNotas(Guid id, AppDbContext db, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Notas) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var notas = await db.ServiceOrderNotes.AsNoTracking()
            .Where(n => n.TenantId == tenantId && n.ServiceOrderId == id)
            .OrderByDescending(n => n.CreatedAt).ToListAsync(ct);
        return Results.Ok(notas.Select(OsMapas.Nota).ToList());
    }

    private static async Task<IResult> CriarNota(Guid id, NotaRequest req, AppDbContext db, IUnitOfWork uow,
        IActivityLogger log, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Notas) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        if (string.IsNullOrWhiteSpace(req.Texto))
            return Erros.Validacao(new Dictionary<string, string> { ["texto"] = "Escreva a nota." });

        var existe = await db.ServiceOrders.AnyAsync(o => o.Id == id && o.TenantId == tenantId, ct);
        if (!existe) return Erros.NotFound("OS não encontrada.");

        var nota = new ServiceOrderNote
        {
            TenantId = tenantId,
            ServiceOrderId = id,
            AuthorId = Usuario.UserId(ctx),
            AuthorName = Usuario.Nome(ctx),
            Body = req.Texto.Trim(),
            Visibility = req.Visibilidade,
        };
        db.ServiceOrderNotes.Add(nota);

        log.Log(OsEventKeys.EntidadeOs, id, "os.nota", new { visibilidade = req.Visibilidade.ToString(), nota.Id });
        await uow.CommitAsync(ct);
        return Results.Created($"/api/os/{id}/notas", OsMapas.Nota(nota));
    }

    private static async Task<IResult> ListarContatos(Guid id, AppDbContext db, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.ContatoRegistrar) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var contatos = await db.ContactAttempts.AsNoTracking()
            .Where(c => c.TenantId == tenantId && c.ServiceOrderId == id)
            .OrderByDescending(c => c.CreatedAt).ToListAsync(ct);
        return Results.Ok(contatos.Select(OsMapas.Contato).ToList());
    }

    private static async Task<IResult> CriarContato(Guid id, ContatoRequest req, AppDbContext db, IUnitOfWork uow,
        IActivityLogger log, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.ContatoRegistrar) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var os = await db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == id && o.TenantId == tenantId, ct);
        if (os is null) return Erros.NotFound("OS não encontrada.");

        var contato = new ContactAttempt
        {
            TenantId = tenantId,
            ServiceOrderId = id,
            Channel = req.Canal,
            Result = req.Resultado,
            Note = req.Nota,
            NextAttemptAt = req.ProximaTentativa,
            ActorId = Usuario.UserId(ctx),
            ActorName = Usuario.Nome(ctx),
        };
        db.ContactAttempts.Add(contato);

        // "Respondeu" conta como resposta do cliente: tira a OS da fila do `radar.no_reply`.
        if (req.Resultado is not ContactResult.NoAnswer) os.CustomerRepliedAt = DateTime.UtcNow;

        log.Log(OsEventKeys.EntidadeOs, id, "os.contato",
            new { canal = req.Canal.ToString(), resultado = req.Resultado.ToString(), req.ProximaTentativa });

        await uow.CommitAsync(ct);

        // RN/OS-09: "quer agendar" abre a agenda já com a OS (T04, sem criar segunda OS).
        var sugestao = req.Resultado == ContactResult.WantsSchedule ? "agendar" : null;
        return Results.Created($"/api/os/{id}/contatos", new ContatoResposta(OsMapas.Contato(contato), sugestao));
    }

    private static async Task<IResult> Timeline(Guid id, TimelineService timeline, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Ver) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var itens = await timeline.DaOsAsync(tenantId, id, ct);
        return Results.Ok(itens.Select(OsMapas.Timeline).ToList());
    }

    // ═════════════════════════════ anexos ═════════════════════════════

    private static async Task<IResult> EnviarAnexo(Guid id, HttpContext ctx, AppDbContext db, IUnitOfWork uow,
        AttachmentService anexos, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Ver) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        if (!ctx.Request.HasFormContentType)
            return Erros.BadRequest("Envie o arquivo como multipart/form-data no campo 'arquivo'.");

        var existe = await db.ServiceOrders.AnyAsync(o => o.Id == id && o.TenantId == tenantId, ct);
        if (!existe) return Erros.NotFound("OS não encontrada.");

        var form = await ctx.Request.ReadFormAsync(ct);
        var arquivo = form.Files.GetFile("arquivo") ?? form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
        if (arquivo is null || arquivo.Length == 0)
            return Erros.BadRequest("Nenhum arquivo enviado. Use o campo 'arquivo'.");

        var stage = Enum.TryParse<AttachmentStage>(form["stage"], true, out var s) ? s : AttachmentStage.Other;
        var slot = Enum.TryParse<PhotoSlot>(form["slot"], true, out var sl) ? sl : (PhotoSlot?)null;
        var kind = Enum.TryParse<AttachmentKind>(form["kind"], true, out var k) ? k : TipoPeloArquivo(arquivo.ContentType);
        var visivel = bool.TryParse(form["visivelCliente"], out var v) ? v : (bool?)null;
        var quoteItemId = Guid.TryParse(form["quoteItemId"], out var qi) ? qi : (Guid?)null;
        var checklistResultId = Guid.TryParse(form["checklistResultId"], out var cr) ? cr : (Guid?)null;

        await using var stream = arquivo.OpenReadStream();
        var (anexo, falha) = await anexos.SalvarAsync(tenantId, id, stream, arquivo.FileName, arquivo.ContentType,
            arquivo.Length, kind, stage, slot, form["legenda"].FirstOrDefault(), visivel, quoteItemId, checklistResultId,
            Usuario.UserId(ctx), Usuario.Nome(ctx), ct: ct);

        if (falha is not null) return Falha(falha);

        await uow.CommitAsync(ct);
        await AtualizarFotoDoVeiculoAsync(db, uow, tenantId, id, ct);
        return Results.Created($"/api/os/{id}/anexos/{anexo!.Id}", OsMapas.Anexo(anexo, anexos.Url(anexo)));
    }

    private static async Task<IResult> ReservarAnexos(Guid id, AnexosPendentesRequest req, AppDbContext db,
        IUnitOfWork uow, AttachmentService anexos, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Ver) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var existe = await db.ServiceOrders.AnyAsync(o => o.Id == id && o.TenantId == tenantId, ct);
        if (!existe) return Erros.NotFound("OS não encontrada.");

        var reservados = anexos.ReservarAsync(tenantId, id, req.Quantidade, req.Stage, req.Slots,
            Usuario.UserId(ctx), Usuario.Nome(ctx));
        await uow.CommitAsync(ct);

        return Results.Ok(reservados.Select(a => OsMapas.Anexo(a, null)).ToList());
    }

    private static async Task<IResult> AtualizarAnexo(Guid id, Guid anexoId, HttpContext ctx, IUnitOfWork uow,
        AttachmentService anexos, AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Ver) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        // Dois usos na mesma rota (API §7): multipart conclui um upload pendente; JSON edita legenda.
        if (ctx.Request.HasFormContentType)
        {
            var form = await ctx.Request.ReadFormAsync(ct);
            var arquivo = form.Files.GetFile("arquivo") ?? form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
            if (arquivo is null || arquivo.Length == 0)
                return Erros.BadRequest("Nenhum arquivo enviado. Use o campo 'arquivo'.");

            await using var stream = arquivo.OpenReadStream();
            var (concluido, falha) = await anexos.ConcluirAsync(tenantId, anexoId, stream, arquivo.FileName,
                arquivo.ContentType, arquivo.Length, Usuario.UserId(ctx), Usuario.Nome(ctx), ct);
            if (falha is not null) return Falha(falha);

            await uow.CommitAsync(ct);
            await AtualizarFotoDoVeiculoAsync(db, uow, tenantId, id, ct);
            return Results.Ok(OsMapas.Anexo(concluido!, anexos.Url(concluido!)));
        }

        var req = await ctx.Request.ReadFromJsonAsync<AnexoEditarRequest>(ct);
        if (req is null) return Erros.BadRequest("Informe legenda ou visibilidade.");

        var (anexo, erroEdicao) = await anexos.AtualizarAsync(tenantId, anexoId, req.Legenda, req.VisivelCliente,
            Usuario.UserId(ctx), Usuario.Nome(ctx), ct);
        if (erroEdicao is not null) return Falha(erroEdicao);

        await uow.CommitAsync(ct);
        return Results.Ok(OsMapas.Anexo(anexo!, anexos.Url(anexo!)));
    }

    private static async Task<IResult> RemoverAnexo(Guid id, Guid anexoId, IUnitOfWork uow, AttachmentService anexos,
        AppDbContext db, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Ver) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var falha = await anexos.RemoverAsync(tenantId, anexoId, Usuario.UserId(ctx), Usuario.Nome(ctx), ct);
        if (falha is not null) return Falha(falha);

        await uow.CommitAsync(ct);
        await AtualizarFotoDoVeiculoAsync(db, uow, tenantId, id, ct);
        return Results.NoContent();
    }

    /// <summary>
    /// Foto de entrada entrou ou saiu: a foto do CARRO pode ter mudado (VEI-09).
    ///
    /// Roda DEPOIS do commit de propósito — antes dele o anexo novo ainda não existe no banco e a
    /// releitura escolheria a foto da entrada anterior. Só grava de novo quando mudou algo.
    /// </summary>
    private static async Task AtualizarFotoDoVeiculoAsync(AppDbContext db, IUnitOfWork uow, Guid tenantId,
        Guid osId, CancellationToken ct)
    {
        var veiculoId = await db.ServiceOrders.AsNoTracking()
            .Where(o => o.Id == osId && o.TenantId == tenantId)
            .Select(o => o.VehicleId)
            .FirstOrDefaultAsync(ct);
        if (veiculoId == Guid.Empty) return;

        if (await FotoDoVeiculo.RecalcularAsync(db, tenantId, veiculoId, ct))
            await uow.CommitAsync(ct);
    }

    // ═════════════════════════════ entrega ═════════════════════════════

    private static async Task<IResult> PreConferenciaDaEntrega(Guid id, DeliveryService entrega, HttpContext ctx,
        CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Entregar) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var pre = await entrega.PreConferenciaAsync(tenantId, id, ct);
        if (pre is null) return Erros.NotFound("OS não encontrada.");

        return Results.Ok(new EntregaResposta(
            pre.OsId, pre.Numero, pre.KmEntrada, pre.KmSaidaSugerido, pre.Pertences, pre.Total, pre.Saldo,
            pre.FinanceiroLigado, pre.Termo,
            pre.Itens.Select(i => new ItemDaPreConferencia(i.QuoteItemId, i.Descricao, i.Tipo, i.Urgencia,
                i.Execucao, i.Executado, i.Total, i.MotivoDeNaoFeito, i.Quantidade)).ToList(),
            pre.Garantias.Select(gr => new GarantiaPrevistaDto(gr.QuoteItemId, gr.Descricao, gr.Ate, gr.AteKm)).ToList(),
            pre.Rascunho,
            pre.AguardandoAssinatura is null
                ? null
                : new AguardandoAssinaturaDto(pre.AguardandoAssinatura.SolicitadoEm, pre.AguardandoAssinatura.LinkPublico,
                    pre.AguardandoAssinatura.Aceite is null
                        ? null
                        : new AceiteResumoDto(pre.AguardandoAssinatura.Aceite.Id, pre.AguardandoAssinatura.Aceite.Nome,
                            pre.AguardandoAssinatura.Aceite.AceitoEm, pre.AguardandoAssinatura.Aceite.Metodo)),
            pre.NomeSugerido, pre.LinkPublico));
    }

    private static async Task<IResult> Entregar(Guid id, EntregaRequest req, AppDbContext db, DeliveryService entrega,
        IServiceOrderService servico, OsLinks links, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Entregar) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var pedido = new DeliveryService.PedidoDeEntrega(
            TenantId: tenantId,
            OsId: id,
            KmSaida: req.KmSaida,
            Itens: (req.Itens ?? []).Select(i => new DeliveryService.ItemDaEntrega(i.QuoteItemId, i.Executado, i.Justificativa)).ToList(),
            PertencesConferidos: req.PertencesConferidos,
            Aceite: new DeliveryService.AceiteDaEntrega(req.Aceite.Metodo, req.Aceite.NomeAssinante,
                req.Aceite.AssinaturaBase64, req.Aceite.Documento, req.Aceite.Vinculo, req.Aceite.AceiteId),
            Fiscal: req.Fiscal is null
                ? null
                : new DeliveryService.FiscalDaEntrega(req.Fiscal.Tipo, req.Fiscal.Numero, req.Fiscal.EmitidaEm, req.Fiscal.Url),
            CorrigirKm: req.CorrigirKm,
            PagarDepois: req.PagarDepois,
            RowVersion: req.RowVersion,
            Papel: Usuario.Papel(ctx),
            AtorId: Usuario.UserId(ctx),
            AtorNome: Usuario.Nome(ctx),
            Ip: Usuario.Ip(ctx),
            UserAgent: ctx.Request.Headers.UserAgent.ToString(),
            MensagemDoLink: req.MensagemDoLink);

        // Caminho "assinar no celular do cliente": guarda o rascunho e devolve 202. A OS fica Pronto.
        if (req.Aceite.Metodo == AcceptanceMethod.PublicLink && req.Aceite.AceiteId is null)
        {
            var (aguardando, estado, falhaLink) = await entrega.PedirAssinaturaAsync(pedido, ct);
            if (falhaLink is not null) return Falha(falhaLink);
            return Results.Json(new EntregaAguardando(aguardando,
                new AguardandoAssinaturaDto(estado!.SolicitadoEm, estado.LinkPublico, null)),
                statusCode: StatusCodes.Status202Accepted);
        }

        var (resultado, falha) = await entrega.ConcluirAsync(pedido, ct);
        if (falha is not null) return Falha(falha, saldo: falha.Code == CodigosDeErro.PagamentoPendente);

        var resumo = await ResumoAsync(db, tenantId, resultado!.Os, ctx, ct, servico);
        return Results.Ok(new EntregaConcluida(
            resumo,
            resultado.Garantias.Select(gr => new GarantiaPrevistaDto(gr.QuoteItemId, gr.Descricao, gr.Ate, gr.AteKm)).ToList(),
            resultado.Comissoes,
            resultado.Eventos,
            links.Acompanhamento(resultado.Os),
            resultado.RegistrosDeManutencao));
    }

    private static async Task<IResult> CancelarAssinatura(Guid id, DeliveryService entrega, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Entregar) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var falha = await entrega.CancelarAssinaturaAsync(tenantId, id, Usuario.UserId(ctx), Usuario.Nome(ctx), ct);
        if (falha is not null) return Falha(falha);
        return Results.NoContent();
    }

    // ═════════════════════════════ garantia, impressão, link e mensagem ═════════════════════════════

    /// <summary>
    /// <c>POST /api/os/{id}/garantia/abrir</c> — valida as garantias e devolve a URL do wizard que cria
    /// a OS de retorno (<c>Origin=Warranty</c>). A ENTIDADE <c>ServiceWarranty</c> é do módulo
    /// <c>garantia</c>: aqui só se lê, pela ponte.
    /// </summary>
    private static async Task<IResult> AbrirGarantia(Guid id, AbrirGarantiaRequest req, AppDbContext db,
        OsBridge ponte, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Garantia.Acionar) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var os = await db.ServiceOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id && o.TenantId == tenantId, ct);
        if (os is null) return Erros.NotFound("OS não encontrada.");

        var ativas = await ponte.GarantiasDoVeiculoAsync(tenantId, os.VehicleId, ct);
        var pedidas = req.GarantiaIds ?? [];
        var validas = ativas.Where(g => pedidas.Contains(g.Id)).ToList();

        if (pedidas.Count == 0 || validas.Count != pedidas.Count)
            return Erros.BadRequest("Selecione garantias ativas deste veículo para abrir o retorno.",
                Erros.Codigos.Validacao);

        var itens = validas.Select(g => g.Id).ToList();
        var url = $"/os/nova?garantia={os.Id}&itens={string.Join(',', itens)}";
        return Results.Ok(new AbrirGarantiaResposta(url, itens));
    }

    private static async Task<IResult> Imprimir(Guid id, PrintService impressao, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Ver) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var html = await impressao.HtmlAsync(tenantId, id, paraCliente: false, ct);
        if (html is null) return Erros.NotFound("OS não encontrada.");
        return Results.Content(html, "text/html; charset=utf-8");
    }

    private static async Task<IResult> RotacionarLink(Guid id, AppDbContext db, IUnitOfWork uow, IActivityLogger log,
        OsLinks links, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Ver) is { } erro) return erro;
        var papel = Usuario.Papel(ctx);
        // API §7 marca esta ação como R, C, G, O: mecânico não derruba o link do cliente.
        if (papel is not (UserRole.Owner or UserRole.Manager or UserRole.Receptionist or UserRole.Sales))
            return Erros.Forbidden();

        var tenantId = Usuario.Tenant(ctx);
        var os = await db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == id && o.TenantId == tenantId, ct);
        if (os is null) return Erros.NotFound("OS não encontrada.");

        os.PublicTokenVersion += 1;
        log.Log(OsEventKeys.EntidadeOs, os.Id, "os.link_rotacionado", new { versao = os.PublicTokenVersion });
        await uow.CommitAsync(ct);

        return Results.Ok(new LinkRotacionadoResposta(links.Acompanhamento(os), os.PublicTokenVersion));
    }

    /// <summary>
    /// Mensagem avulsa ao cliente a partir da OS (<c>service_order.manual_message</c>). O envio em si
    /// é do módulo <c>mensagens</c>: aqui só publica o evento com o texto já pronto.
    /// </summary>
    private static async Task<IResult> EnviarMensagem(Guid id, MensagemRequest req, AppDbContext db, IUnitOfWork uow,
        IActivityLogger log, AttachmentService anexos, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Mensagens.EnviarAvulsa) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        if (string.IsNullOrWhiteSpace(req.Texto))
            return Erros.Validacao(new Dictionary<string, string> { ["texto"] = "Escreva a mensagem." });

        var os = await db.ServiceOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id && o.TenantId == tenantId, ct);
        if (os is null) return Erros.NotFound("OS não encontrada.");

        var cliente = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == os.CustomerId, ct);
        // Os dois casos diziam a MESMA frase, e são problemas diferentes: "não tem telefone" manda
        // a recepção abrir a ficha e cadastrar o número — mas a ficha não existe mais, e a pessoa
        // procura até desistir. Sem chave estrangeira em `customer_id`, apagar o cliente deixa a OS
        // apontando para o vazio (aconteceu na limpeza dos dados de demonstração, 21/12/2026).
        if (cliente is null)
            return Erros.BadRequest("O cliente desta OS não está mais no cadastro.", Erros.Codigos.NaoEncontrado);
        if (string.IsNullOrWhiteSpace(cliente.Phone))
            return Erros.BadRequest("Este cliente não tem telefone cadastrado.", Erros.Codigos.TelefoneInvalido);

        string? midiaUrl = null;
        string? midiaNome = null;
        if (req.MidiaAnexoId is { } anexoId)
        {
            var anexo = await db.Attachments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == anexoId && a.TenantId == tenantId, ct);
            if (anexo is null) return Erros.NotFound("Anexo não encontrado.");
            // 7 dias, não a hora padrão: quem busca a mídia é o provedor de WhatsApp, e isso
            // acontece depois — dentro da janela de envio (08h–20h) e dos retries (1, 5, 30 min).
            // Com o TTL padrão a URL vencia gravada em `OutboxMessage.MediaUrl`, antes de sair.
            midiaUrl = anexos.Url(anexo, AttachmentService.ValidadeDaMidia);
            midiaNome = anexo.FileName;
        }

        var veiculoDaOs = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.Id == os.VehicleId, ct);

        db.AddEvent(new ServiceOrderManualMessageEvent(tenantId, cliente.Id, req.Texto.Trim(), cliente.Phone, os.Id,
            Usuario.UserId(ctx), midiaUrl, midiaUrl is null ? null : "image", midiaNome,
            veiculoModelo: veiculoDaOs?.ModelFamily, osNumero: os.Number));

        log.Log(OsEventKeys.EntidadeOs, os.Id, "os.mensagem", new { tamanho = req.Texto.Length, midia = midiaUrl is not null });
        await uow.CommitAsync(ct);

        return Results.Accepted($"/api/os/{id}", new MensagemResposta(null, "Pending"));
    }

    // ═════════════════════════════ helpers ═════════════════════════════

    /// <summary>
    /// Recorte por papel (REQUISITOS §3): <c>os.ver</c> no modo "próprio" significa que mecânico e
    /// auxiliar só veem as OS atribuídas a eles; estoquista só as que estão aguardando peças.
    /// </summary>
    private static IQueryable<ServiceOrder> AplicarRecorteDoPapel(IQueryable<ServiceOrder> consulta, HttpContext ctx)
    {
        var papel = Usuario.Papel(ctx);
        var usuarioId = Usuario.UserId(ctx);

        return papel switch
        {
            UserRole.Mechanic or UserRole.MechanicAssistant when usuarioId is not null =>
                consulta.Where(o => o.LeadMechanicId == usuarioId),
            UserRole.Stock =>
                consulta.Where(o => o.Status == ServiceOrderStatus.WaitingParts || o.Status == ServiceOrderStatus.Approved),
            _ => consulta,
        };
    }

    /// <summary>Mesma regra do recorte, para o detalhe de uma OS específica.</summary>
    private static bool PodeVerEstaOs(ServiceOrder os, HttpContext ctx)
    {
        var papel = Usuario.Papel(ctx);
        var usuarioId = Usuario.UserId(ctx);
        return papel switch
        {
            UserRole.Mechanic or UserRole.MechanicAssistant => os.LeadMechanicId == usuarioId || os.LeadMechanicId is null,
            _ => true,
        };
    }

    private static IQueryable<ServiceOrder> AplicarFiltros(IQueryable<ServiceOrder> consulta, HttpContext ctx,
        bool ignorarStatus = false)
    {
        var q = ctx.Request.Query;

        if (!ignorarStatus)
        {
            var status = q["status"].Where(s => !string.IsNullOrWhiteSpace(s))
                .SelectMany(s => s!.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                .Select(s => Enum.TryParse<ServiceOrderStatus>(s, true, out var v) ? v : (ServiceOrderStatus?)null)
                .Where(v => v is not null).Select(v => v!.Value).ToList();

            if (status.Count > 0) consulta = consulta.Where(o => status.Contains(o.Status));
            else if (q["fechadas"].FirstOrDefault() == "true")
                consulta = consulta.Where(o => o.Status == ServiceOrderStatus.Delivered || o.Status == ServiceOrderStatus.Cancelled);
            else
                consulta = consulta.Where(o => o.Status != ServiceOrderStatus.Delivered && o.Status != ServiceOrderStatus.Cancelled);
        }

        if (Guid.TryParse(q["mecanicoId"], out var mecanicoId)) consulta = consulta.Where(o => o.LeadMechanicId == mecanicoId);
        if (Guid.TryParse(q["baiaId"], out var baiaId)) consulta = consulta.Where(o => o.BayId == baiaId);
        if (Guid.TryParse(q["clienteId"], out var clienteId)) consulta = consulta.Where(o => o.CustomerId == clienteId);
        if (Guid.TryParse(q["veiculoId"], out var veiculoId)) consulta = consulta.Where(o => o.VehicleId == veiculoId);
        if (Enum.TryParse<ServiceOrderOrigin>(q["origem"], true, out var origem)) consulta = consulta.Where(o => o.Origin == origem);
        if (bool.TryParse(q["clienteAguardando"], out var aguardando)) consulta = consulta.Where(o => o.CustomerWaiting == aguardando);
        if (bool.TryParse(q["noPatio"], out var noPatio) && noPatio)
        {
            var patio = ServiceOrderStateMachine.NoPatio.ToList();
            consulta = consulta.Where(o => patio.Contains(o.Status));
        }

        if (DateTime.TryParse(q["de"], out var de))
            consulta = consulta.Where(o => o.CreatedAt >= DateTime.SpecifyKind(de.Date, DateTimeKind.Utc));
        if (DateTime.TryParse(q["ate"], out var ate))
            consulta = consulta.Where(o => o.CreatedAt < DateTime.SpecifyKind(ate.Date.AddDays(1), DateTimeKind.Utc));

        var busca = q["q"].FirstOrDefault()?.Trim();
        if (!string.IsNullOrWhiteSpace(busca))
        {
            // Número puro acha a OS direto; o resto cai na SearchText (número + placa + cliente).
            if (int.TryParse(busca.TrimStart('#'), out var numero))
                consulta = consulta.Where(o => o.Number == numero || o.SearchText.Contains(Vehicle.NormalizarBusca(busca)));
            else
            {
                var termo = Vehicle.NormalizarBusca(busca);
                consulta = consulta.Where(o => o.SearchText.Contains(termo));
            }
        }

        return consulta;
    }

    /// <summary>
    /// Lista/Kanban → <see cref="OsResumo"/>, tudo em consultas POR LOTE — clientes, veículos,
    /// mecânicos e, com <paramref name="selos"/>, o selo de nível de cada cliente (API §25). Uma
    /// consulta para a página inteira, não uma por linha: o pátio abre isso no celular.
    /// </summary>
    private static async Task<List<OsResumo>> ResumosAsync(AppDbContext db, Guid tenantId, List<ServiceOrder> ordens,
        HttpContext ctx, CancellationToken ct, ITierReader? selos = null)
    {
        if (ordens.Count == 0) return [];

        var clienteIds = ordens.Select(o => o.CustomerId).Distinct().ToList();
        var veiculoIds = ordens.Select(o => o.VehicleId).Distinct().ToList();
        var mecanicoIds = ordens.Where(o => o.LeadMechanicId is not null).Select(o => o.LeadMechanicId!.Value).Distinct().ToList();

        var clientes = await db.Customers.AsNoTracking().Where(c => clienteIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var veiculos = await db.Vehicles.AsNoTracking().Where(v => veiculoIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, ct);
        var mecanicos = mecanicoIds.Count == 0
            ? []
            : await db.AppUsers.AsNoTracking().Where(u => mecanicoIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, ct);

        var telefoneCompleto = await PodeVerTelefoneAsync(db, ctx, ct);

        var selosPorCliente = selos is null
            ? SelosDeNivel.Vazio
            : await SelosDeNivel.LoteAsync(selos, tenantId, clienteIds, ct);

        return ordens.Select(o => OsMapas.Resumo(o,
            clientes.GetValueOrDefault(o.CustomerId),
            veiculos.GetValueOrDefault(o.VehicleId),
            o.LeadMechanicId is { } m ? mecanicos.GetValueOrDefault(m) : null,
            telefoneCompleto,
            selo: selosPorCliente.Do(o.CustomerId))).ToList();
    }

    private static async Task<OsResumo> ResumoAsync(AppDbContext db, Guid tenantId, ServiceOrder os, HttpContext ctx,
        CancellationToken ct, IServiceOrderService? servico = null)
    {
        var cliente = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == os.CustomerId, ct);
        var veiculo = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.Id == os.VehicleId, ct);
        var mecanico = os.LeadMechanicId is null
            ? null
            : await db.AppUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Id == os.LeadMechanicId, ct);
        var telefoneCompleto = await PodeVerTelefoneAsync(db, ctx, ct);
        var rowVersion = (servico as ServiceOrderService)?.RowVersion(os);
        return OsMapas.Resumo(os, cliente, veiculo, mecanico, telefoneCompleto, rowVersion);
    }

    /// <summary>
    /// <c>clientes.telefone_completo</c> resolvido com a flag do tenant: mecânico e auxiliar só veem o
    /// número quando <c>MechanicSeesCustomerPhone</c> está ligado (REQUISITOS §3).
    /// </summary>
    private static async Task<bool> PodeVerTelefoneAsync(AppDbContext db, HttpContext ctx, CancellationToken ct)
    {
        var papel = Usuario.Papel(ctx);
        if (papel is null) return false;

        var modo = Permissoes.ModoDe(papel.Value, Permissoes.Clientes.TelefoneCompleto);
        if (modo == Permissoes.Modo.Nenhum) return false;
        if (modo != Permissoes.Modo.Flag) return true;

        if (!Usuario.TryTenant(ctx, out var tenantId)) return false;
        var settings = await db.TenantSettings.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
        return settings is not null && Permissoes.FlagAtiva(Permissoes.Clientes.TelefoneCompleto, settings);
    }

    /// <summary>
    /// Cria o cliente quando o wizard veio sem id (RN-01: nome + telefone bastam) e semeia o
    /// consentimento transacional pelo <c>ConsentService</c> do módulo <c>clientes</c> — sem
    /// reimplementar a regra de consentimento aqui.
    /// </summary>
    private static async Task<(Customer? Cliente, bool Criado, IResult? Erro)> ResolverClienteAsync(AppDbContext db,
        Guid tenantId, ClienteDaEntrada dados, IConsentService? consentimentos, Guid? atorId, string? ip, CancellationToken ct)
    {
        if (dados.Id is { } id)
        {
            var existente = await db.Customers.FirstOrDefaultAsync(c => c.Id == id && c.TenantId == tenantId, ct);
            return existente is null
                ? (null, false, Erros.NotFound("Cliente não encontrado."))
                : (existente, false, null);
        }

        if (string.IsNullOrWhiteSpace(dados.Nome))
            return (null, false, Erros.Validacao(new Dictionary<string, string> { ["cliente.nome"] = "Informe o nome do cliente." }));
        if (!Telefone.TryNormalizar(dados.Telefone, out var telefone))
            return (null, false, Erros.BadRequest("Telefone inválido. Use DDD + número, ex.: (85) 99999-0000.",
                Erros.Codigos.TelefoneInvalido));

        var cliente = new Customer
        {
            TenantId = tenantId,
            Type = dados.Tipo ?? CustomerType.Individual,
            Name = dados.Nome.Trim(),
            Phone = telefone,
            PhoneIsWhatsApp = dados.TemWhatsApp ?? true,
            Email = string.IsNullOrWhiteSpace(dados.Email) ? null : dados.Email.Trim().ToLowerInvariant(),
            Document = DocumentoNormalizado(dados.Documento),
            Source = "Passante",
        };
        cliente.AtualizarSearchText();
        db.Customers.Add(cliente);

        consentimentos?.SemearNoCadastro(cliente, marketing: null, ConsentSource.Registration, atorId,
            "cadastro na Nova entrada", ip);

        await db.SaveChangesAsync(ct);
        return (cliente, true, null);
    }

    /// <summary>
    /// Cria o veículo quando o wizard veio sem id. Usa <c>Placa</c> (normalização e formato) e
    /// <c>ModelFamily</c> (RN-05) do módulo <c>veiculos</c> — a mesma regra do cadastro normal.
    /// </summary>
    private static async Task<(Vehicle? Veiculo, bool Criado, IResult? Erro)> ResolverVeiculoAsync(AppDbContext db,
        Guid tenantId, VeiculoDaEntrada dados, Guid clienteId, CancellationToken ct)
    {
        if (dados.Id is { } id)
        {
            var existente = await db.Vehicles.FirstOrDefaultAsync(v => v.Id == id && v.TenantId == tenantId, ct);
            return existente is null
                ? (null, false, Erros.NotFound("Veículo não encontrado."))
                : (existente, false, null);
        }

        var placa = Placa.Normalizar(dados.Placa);

        // Placa já cadastrada e ativa: reaproveita em vez de duplicar (RN-03).
        if (placa is not null)
        {
            var mesmaPlaca = await db.Vehicles.FirstOrDefaultAsync(v =>
                v.TenantId == tenantId && v.Plate == placa && v.Status == VehicleStatus.Active, ct);
            if (mesmaPlaca is not null) return (mesmaPlaca, false, null);
        }

        if (string.IsNullOrWhiteSpace(dados.Marca) || string.IsNullOrWhiteSpace(dados.Modelo))
            return (null, false, Erros.Validacao(new Dictionary<string, string>
            {
                ["veiculo.marca"] = "Informe a marca.",
                ["veiculo.modelo"] = "Informe o modelo.",
            }));

        var veiculo = new Vehicle
        {
            TenantId = tenantId,
            CustomerId = clienteId,
            Plate = placa,
            PlateFormat = placa is null ? PlateFormat.None : Placa.Formato(placa),
            Category = dados.Categoria ?? VehicleCategory.Car,
            Brand = dados.Marca.Trim(),
            Model = dados.Modelo.Trim(),
            ModelFamily = ModelFamily.OuDerivar(dados.Familia, dados.Modelo),
            ModelYear = dados.AnoModelo,
            Color = dados.Cor,
            FuelType = dados.Combustivel ?? FuelType.Flex,
            HasTimingBelt = dados.TemCorreiaDentada,
            FipeCode = dados.Fipe?.Codigo,
            FipeValue = dados.Fipe?.Valor,
            FipeReferenceMonth = dados.Fipe?.MesReferencia,
            FipeBrandCode = dados.Fipe?.MarcaCodigo,
            FipeModelCode = dados.Fipe?.ModeloCodigo,
            FipeYearCode = dados.Fipe?.AnoCodigo,
            BrandLogoUrl = OsMapas.LogoDaMarca(dados.Marca),
        };
        veiculo.PreviewImageUrl = OsMapas.ImagemDoModelo(veiculo);
        veiculo.AtualizarSearchText();
        db.Vehicles.Add(veiculo);

        await db.SaveChangesAsync(ct);
        return (veiculo, true, null);
    }

    private static async Task<Attachment?> VincularArquivoAsync(AppDbContext db, AttachmentService anexos,
        Guid tenantId, Guid osId, ArquivoDaEntrada arquivo, Guid? atorId, CancellationToken ct)
    {
        // O arquivo subiu por POST /api/arquivos antes de a OS existir (API §23), e o que chega aqui
        // é a CHAVE devolvida lá — não um id de Attachment. O upload guarda o arquivo e não cria
        // linha nenhuma: a linha nasce aqui, quando a OS passa a existir e há a quem pendurá-la.
        var chave = arquivo.ArquivoId?.Trim();
        if (string.IsNullOrWhiteSpace(chave) || !LocalFileStorage.ChaveValida(chave)) return null;

        // A chave carrega o tenant (`tenants/{id}/…`). Conferir aqui impede que um corpo montado à
        // mão pendure na própria OS um arquivo de OUTRA oficina — o upload é por tenant, mas nada
        // impediria mandar a chave alheia neste campo.
        if (IFileStorage.TenantDaChave(chave) is { } dono && dono != tenantId) return null;

        // Mesma chave já pendurada (reenvio do formulário, ou foto reaproveitada): move em vez de
        // duplicar. Duas linhas para o mesmo arquivo viram duas fotos iguais na OS.
        var jaExiste = await db.Attachments.FirstOrDefaultAsync(a => a.StorageKey == chave && a.TenantId == tenantId, ct);
        if (jaExiste is not null)
        {
            jaExiste.ServiceOrderId = osId;
            jaExiste.EntityType = "ServiceOrder";
            jaExiste.EntityId = osId;
            jaExiste.Stage ??= AttachmentStage.CheckIn;
            jaExiste.Slot ??= arquivo.Slot;
            if (!string.IsNullOrWhiteSpace(arquivo.Legenda)) jaExiste.Caption = arquivo.Legenda;
            return jaExiste;
        }

        var tipo = LocalFileStorage.TipoPelaExtensao(chave);
        var anexo = new Attachment
        {
            TenantId = tenantId,
            EntityType = "ServiceOrder",
            EntityId = osId,
            ServiceOrderId = osId,
            Kind = TipoPeloArquivo(tipo),
            Stage = AttachmentStage.CheckIn,
            Slot = arquivo.Slot,
            FileName = Path.GetFileName(chave),
            ContentType = tipo,
            SizeBytes = 0,
            StorageKey = chave,
            Caption = arquivo.Legenda,
            VisibleToCustomer = true,
            // `Uploaded` e não `Pending`: o arquivo JÁ está no armazenamento — foi o upload que
            // devolveu esta chave. `Pending` era a herança de quando a chave não chegava até aqui,
            // e deixava toda foto do check-in marcada como incompleta para sempre.
            UploadStatus = UploadStatus.Uploaded,
            UploadedById = atorId,
        };
        db.Attachments.Add(anexo);
        return anexo;
    }

    /// <summary>CPF ou CNPJ só com o conteúdo, conforme o que a pessoa digitou (RN-02).</summary>
    private static string? DocumentoNormalizado(string? valor) => Documentos.TipoDe(valor) switch
    {
        Documentos.Tipo.Cpf => Documentos.NormalizarCpf(valor),
        Documentos.Tipo.Cnpj => Documentos.NormalizarCnpj(valor),
        _ => null,
    };

    private static AttachmentKind TipoPeloArquivo(string? contentType) => contentType switch
    {
        not null when contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase) => AttachmentKind.Photo,
        not null when contentType.StartsWith("video/", StringComparison.OrdinalIgnoreCase) => AttachmentKind.Video,
        "application/pdf" => AttachmentKind.Document,
        _ => AttachmentKind.Other,
    };


    private static IReadOnlyList<string> Lista(JsonElement raiz, string nome) =>
        raiz.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String)
                .Select(e => e.GetString()!).Where(s => !string.IsNullOrWhiteSpace(s)).ToList()
            : [];

    /// <summary>Traduz o <see cref="OsErro"/> dos serviços para a resposta HTTP de API §0/§24.</summary>
    private static IResult Falha(OsErro erro, bool saldo = false)
    {
        if (erro.SemPermissao) return Erros.Forbidden(erro.Mensagem);

        // 400 `pagamento_pendente` leva o saldo no corpo (API §7), para a tela já mostrar quanto falta.
        if (erro.Code == CodigosDeErro.PagamentoPendente)
            return Results.BadRequest(new { error = erro.Mensagem, code = erro.Code, saldo = erro.Saldo ?? 0m });

        return erro.Code switch
        {
            CodigosDeErro.NaoEncontrado => Erros.NotFound(erro.Mensagem),
            CodigosDeErro.ConflitoEdicao => Erros.ConflitoEdicao(),
            CodigosDeErro.TransicaoInvalida => Results.Json(
                new { error = erro.Mensagem, code = erro.Code, motivos = erro.Motivos ?? [] },
                statusCode: StatusCodes.Status409Conflict),
            CodigosDeErro.OsAbertaParaVeiculo => Results.Json(
                new { error = erro.Mensagem, code = erro.Code, osId = erro.OsId, osNumero = erro.OsNumero },
                statusCode: StatusCodes.Status409Conflict),
            CodigosDeErro.EntregaJaAssinada or CodigosDeErro.EntregaNaoDisponivel =>
                Erros.Conflict(erro.Mensagem, erro.Code),
            CodigosDeErro.ArquivoGrande => Results.Json(new { error = erro.Mensagem, code = erro.Code },
                statusCode: StatusCodes.Status413PayloadTooLarge),
            CodigosDeErro.LinkInvalido => Erros.NotFound(erro.Mensagem, erro.Code),
            _ => Erros.BadRequest(erro.Mensagem, erro.Code),
        };
    }
}
