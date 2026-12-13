using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Execution;
using MareAuto.Infrastructure.Services.Quotes;
using MareAuto.Infrastructure.Services.ServiceOrders;
using Microsoft.EntityFrameworkCore;
using OsDtos = MareAuto.API.Endpoints.Os;

namespace MareAuto.API.Endpoints.Execucao;

/// <summary>
/// <c>/api/execucao</c> (API §9) — o pátio da oficina.
///
/// Três regras valem em todas as rotas:
/// <list type="number">
///   <item><b>Mudança de status passa pela máquina de estados</b> (DOMINIO §3): nenhuma rota aqui
///   escreve <c>ServiceOrder.Status</c>; iniciar cronômetro, pedir peça bloqueante e marcar pronto
///   pedem T10/T19/T20/T22/T23/T25 ao <see cref="IServiceOrderService"/>, que publica os eventos.</item>
///   <item><b>Modo "próprio" da matriz de permissões</b> (REQUISITOS §3): mecânico e auxiliar só
///   mexem na OS atribuída a eles (ou numa sem responsável, que é o carro que ninguém pegou ainda);
///   <c>execucao.patio_geral</c> é que libera ver o pátio inteiro.</item>
///   <item><b>Toda mutação grava <c>ActivityLog</c></b> e confirma por <c>IUnitOfWork</c> — os
///   serviços do módulo fazem as duas coisas, as rotas não repetem.</item>
/// </list>
/// </summary>
public sealed class ExecucaoEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/execucao").WithTags("Execução").RequireAuthorization()
            .RequireRateLimiting(LimiteDeRequisicoes.Api);

        g.MapGet("/patio", Patio);

        g.MapGet("/os/{osId:guid}", DaOs);
        g.MapGet("/os/{osId:guid}/apontamentos", Apontamentos);

        g.MapPost("/os/{osId:guid}/cronometro/iniciar", Iniciar);
        g.MapPost("/os/{osId:guid}/cronometro/pausar", Pausar);
        g.MapPost("/os/{osId:guid}/cronometro/retomar", Retomar);
        g.MapPost("/os/{osId:guid}/apontamento-manual", ApontamentoManualRota);

        g.MapPatch("/os/{osId:guid}/itens/{itemId:guid}/execucao", ExecucaoDeItem);

        g.MapGet("/os/{osId:guid}/pedidos-peca", PedidosDaOs);
        g.MapPost("/os/{osId:guid}/pedidos-peca", CriarPedido);
        g.MapGet("/pedidos-peca", FilaDePedidos);
        g.MapPatch("/pedidos-peca/{id:guid}", AtualizarPedido);

        g.MapGet("/os/{osId:guid}/checklists", Checklists);
        g.MapPut("/os/{osId:guid}/checklists/{templateId:guid}/itens/{itemId:guid}", ResponderChecklist);
        g.MapPost("/os/{osId:guid}/checklists/resultados/{resultadoId:guid}/adicionar-ao-orcamento", AdicionarAoOrcamento);

        g.MapPost("/os/{osId:guid}/marcar-pronto", MarcarPronto);
    }

    // ═════════════════════════════ pátio ═════════════════════════════

    private static async Task<IResult> Patio(AppDbContext db, PatioService patio, IFileStorage storage,
        HttpContext ctx, CancellationToken ct)
    {
        // Mecânico/auxiliar entram por `os.ver` no modo próprio; gerente, dono e recepção pelo
        // `execucao.patio_geral` (REQUISITOS §3).
        var geral = Permissoes.Pode(ctx, Permissoes.Execucao.PatioGeral);
        if (!geral && !Permissoes.Pode(ctx, Permissoes.Os.Ver)) return Erros.Forbidden();

        var tenantId = Usuario.Tenant(ctx);
        var usuarioId = Usuario.UserId(ctx);
        var filtro = LerFiltro(ctx.Request.Query["filtro"].FirstOrDefault());
        var mecanicoId = Guid.TryParse(ctx.Request.Query["mecanicoId"].FirstOrDefault(), out var m) ? m : (Guid?)null;

        var resultado = await patio.CardsAsync(tenantId, filtro, mecanicoId, usuarioId, apenasDoUsuario: !geral, ct);
        var telefone = await PodeVerTelefoneAsync(db, ctx, ct);

        return Results.Ok(new PatioResposta(
            // A FOTO DAQUELE CARRO, quando a oficina já tirou uma no check-in. Sem isto o pátio
            // caía na imagem do MODELO — útil para reconhecer de longe, mas é um Argo genérico, não
            // o Argo que está no elevador. A URL precisa ser assinada: `<img src>` não manda
            // `Authorization`, e sem assinatura a rota de arquivo responde 404 em silêncio.
            resultado.Cards.Select(c => ExecucaoMapas.Card(c, telefone, ImagemDoCarro.Url(storage, c.Veiculo),
                FotoDePerfil.Url(storage, c.Mecanico))).ToList(),
            geral ? resultado.Cargas.Select(ExecucaoMapas.Carga).ToList() : [],
            NomeDoFiltro(filtro),
            geral));
    }

    private static PatioService.Filtro LerFiltro(string? valor) => valor?.ToLowerInvariant() switch
    {
        "todas" => PatioService.Filtro.Todas,
        "aguardando_pecas" => PatioService.Filtro.AguardandoPecas,
        _ => PatioService.Filtro.Hoje,
    };

    private static string NomeDoFiltro(PatioService.Filtro f) => f switch
    {
        PatioService.Filtro.Todas => "todas",
        PatioService.Filtro.AguardandoPecas => "aguardando_pecas",
        _ => "hoje",
    };

    // ═════════════════════════════ visão do mecânico ═════════════════════════════

    private static async Task<IResult> DaOs(Guid osId, AppDbContext db,
        IWorkLogService apontamentos, IChecklistService checklists, IPartRequestService pedidos, IReadyService pronto,
        ExecucaoBridge orcamento, AttachmentService anexos, HttpContext ctx, CancellationToken ct)
    {
        var (os, erro) = await OsPermitidaAsync(db, ctx, osId, Permissoes.Os.Ver, ct);
        if (erro is not null) return erro;

        var tenantId = os!.TenantId;
        var agora = DateTime.UtcNow;
        var usuarioId = Usuario.UserId(ctx);

        var itens = await orcamento.ItensAsync(tenantId, osId, ct);
        var tempos = await apontamentos.DaOsAsync(tenantId, osId, ct);
        var nomes = await NomesDeUsuariosAsync(db, tenantId, tempos.Apontamentos.Select(a => a.UserId), ct);
        var aberto = tempos.Apontamentos.FirstOrDefault(a => a.EstaAberto && a.UserId == usuarioId);

        var listaDePedidos = await pedidos.DaOsAsync(tenantId, osId, ct);
        var nomesDePedidos = await NomesDeUsuariosAsync(db, tenantId,
            listaDePedidos.SelectMany(p => new[] { p.RequestedById, p.HandledById ?? Guid.Empty }), ct);

        var listaDeChecklists = await checklists.DaOsAsync(tenantId, osId, ct);
        var conferencia = await pronto.ConferirAsync(tenantId, osId, Usuario.Papel(ctx), ct, usuarioId);

        var fotos = (await anexos.DaOsAsync(tenantId, osId, ct))
            .Where(a => a.Kind == AttachmentKind.Photo
                        && a.Stage is AttachmentStage.CheckIn or AttachmentStage.Diagnosis or AttachmentStage.Execution)
            .OrderBy(a => a.CreatedAt)
            .Select(a => ExecucaoMapas.Foto(a, anexos.Url(a)))
            .ToList();

        var resumo = await ResumoAsync(db, os, ctx, ct);
        var acoes = AcoesPermitidas(os, aberto is not null, itens, conferencia);

        return Results.Ok(new ExecucaoDaOsResposta(
            resumo,
            os.CustomerComplaint,
            os.Diagnosis,
            ExecucaoMapas.Cronometro(aberto, tempos.MinutosTotais, agora),
            itens.Select(i => ExecucaoMapas.Item(i, tempos.PorItem.GetValueOrDefault(i.Id))).ToList(),
            tempos.Apontamentos.Select(a => ExecucaoMapas.Apontamento(a, nomes.GetValueOrDefault(a.UserId), agora)).ToList(),
            tempos.MinutosTotais,
            listaDePedidos.Select(p => ExecucaoMapas.Pedido(p, os.Number,
                nomesDePedidos.GetValueOrDefault(p.RequestedById),
                p.HandledById is { } h ? nomesDePedidos.GetValueOrDefault(h) : null)).ToList(),
            listaDeChecklists.Select(ExecucaoMapas.Checklist).ToList(),
            fotos,
            ExecucaoMapas.PrePronto(conferencia),
            acoes,
            RowVersion(db, os)));
    }

    /// <summary>Ações que a aba Execução pode oferecer — a tela nunca mostra botão que o servidor recusa.</summary>
    private static List<string> AcoesPermitidas(ServiceOrder os, bool cronometroAtivo,
        IReadOnlyList<ExecucaoBridge.ItemDaExecucao> itens, PreConferenciaDePronto conferencia)
    {
        var acoes = new List<string>();
        var aprovados = itens.Count(i => i.Aprovado);
        var concluidos = itens.Count(i => i.Aprovado && !i.EmAberto);

        if (cronometroAtivo) acoes.Add(PatioService.Acoes.Pausar);
        else if (WorkLogService.AlvoDaTransicao(os.Status, WorkLogType.Work) is not null
                 || WorkLogService.AlvoDaTransicao(os.Status, WorkLogType.Diagnosis) is not null
                 || WorkLogService.PodeApontarSemTransicao(os.Status))
            acoes.Add(aprovados > 0 && concluidos > 0 ? PatioService.Acoes.Retomar : PatioService.Acoes.Iniciar);

        if (os.EstaAberta) acoes.Add("pedir_peca");
        if (conferencia.PodeMarcar || os.Status == ServiceOrderStatus.InProgress) acoes.Add(PatioService.Acoes.MarcarPronto);
        return acoes;
    }

    private static async Task<IResult> Apontamentos(Guid osId, AppDbContext db, IWorkLogService apontamentos,
        ExecucaoBridge orcamento, HttpContext ctx, CancellationToken ct)
    {
        var (os, erro) = await OsPermitidaAsync(db, ctx, osId, Permissoes.Os.Ver, ct);
        if (erro is not null) return erro;

        var agora = DateTime.UtcNow;
        var tempos = await apontamentos.DaOsAsync(os!.TenantId, osId, ct);
        var nomes = await NomesDeUsuariosAsync(db, os.TenantId, tempos.Apontamentos.Select(a => a.UserId), ct);
        var itens = await orcamento.ItensAsync(os.TenantId, osId, ct);

        return Results.Ok(new ApontamentosResposta(
            tempos.Apontamentos.Select(a => ExecucaoMapas.Apontamento(a, nomes.GetValueOrDefault(a.UserId), agora)).ToList(),
            tempos.MinutosTotais,
            tempos.PorItem.Select(kv => new TotalPorItemDto(
                kv.Key == Guid.Empty ? null : kv.Key,
                kv.Key == Guid.Empty ? "Sem item (OS)" : itens.FirstOrDefault(i => i.Id == kv.Key)?.Descricao,
                kv.Value)).ToList(),
            tempos.PorUsuario.Select(kv => new TotalPorUsuarioDto(kv.Key, nomes.GetValueOrDefault(kv.Key), kv.Value)).ToList()));
    }

    // ═════════════════════════════ cronômetro ═════════════════════════════

    private static Task<IResult> Iniciar(Guid osId, IniciarCronometroBody? body, AppDbContext db,
        IWorkLogService apontamentos, IServiceOrderService servico, HttpContext ctx, CancellationToken ct) =>
        IniciarOuRetomar(osId, body, db, apontamentos, servico, ctx, retomando: false, ct);

    private static Task<IResult> Retomar(Guid osId, IniciarCronometroBody? body, AppDbContext db,
        IWorkLogService apontamentos, IServiceOrderService servico, HttpContext ctx, CancellationToken ct) =>
        IniciarOuRetomar(osId, body, db, apontamentos, servico, ctx, retomando: true, ct);

    private static async Task<IResult> IniciarOuRetomar(Guid osId, IniciarCronometroBody? body, AppDbContext db,
        IWorkLogService apontamentos, IServiceOrderService servico, HttpContext ctx, bool retomando, CancellationToken ct)
    {
        // `permitirOutroResponsavel`: aqui a OS de OUTRA pessoa não é 403 de cara — é a conversa
        // de assumir, logo abaixo. Sem isto o mecânico levava "Esta OS está atribuída a outra
        // pessoa." e não havia caminho nenhum: nem trabalhar, nem assumir, nem entender.
        var (os, erro) = await OsPermitidaAsync(db, ctx, osId, Permissoes.Execucao.Apontar, ct,
            permitirOutroResponsavel: true);
        if (erro is not null) return erro;

        var usuarioId = Usuario.UserId(ctx);
        if (usuarioId is null) return Erros.Unauthorized();

        var tipoTexto = body?.Tipo;
        var tipo = string.IsNullOrWhiteSpace(tipoTexto)
            ? TipoPadrao(os!.Status)
            : ExecucaoMapas.Enum<WorkLogType>(tipoTexto);
        if (tipo is null)
            return Erros.BadRequest($"Tipo de apontamento inválido. Use: {ExecucaoMapas.Valores<WorkLogType>()}.");

        // ── QUEM COMEÇA O SERVIÇO É O RESPONSÁVEL ──
        //
        // Pedido do dono em 13/12/2026: "é para poder retomar o serviço só se eu for o responsável;
        // se estiver em outra responsabilidade, avise que vou ficar como responsável; auxiliar não
        // pode".
        //
        // O que havia: a atribuição automática só acontecia quando NÃO havia responsável E o papel
        // era mecânico ou auxiliar. Dono e gerente, que têm alcance total, pegavam o carro de
        // qualquer um, cronometravam, e a responsabilidade continuava com o outro — o pátio
        // mostrando o João enquanto quem estava com o carro era outra pessoa.
        var papel = Usuario.Papel(ctx);
        var podeSerResponsavel = PodeSerResponsavel(papel);
        var ehOResponsavel = os!.LeadMechanicId == usuarioId;

        if (!ehOResponsavel && podeSerResponsavel)
        {
            // Carro de OUTRA pessoa exige confirmação explícita. O servidor não adivinha se foi
            // troca combinada ou toque errado num botão de 56 px — e tomar o carro de alguém em
            // silêncio é pior que recusar.
            if (os.LeadMechanicId is not null && body?.Assumir != true)
            {
                var atual = await db.AppUsers.AsNoTracking()
                    .Where(u => u.Id == os.LeadMechanicId).Select(u => u.Name).FirstOrDefaultAsync(ct);
                return Erros.Conflict(
                    $"Esta OS é de {atual ?? "outra pessoa"}. Ao começar, você passa a ser o responsável.",
                    CodigoDeTrocaDeResponsavel);
            }

            // Sem responsável, ou com a troca confirmada: a responsabilidade acompanha quem põe a
            // mão no carro. É isso que faz o pátio dizer a verdade — e é o que evita o mecânico
            // trabalhar a OS inteira e não poder marcar pronto no fim (REQUISITOS §3).
            await servico.AtribuirAsync(os.TenantId, os.Id, usuarioId, null, usuarioId, Usuario.Nome(ctx), null, ct);
        }
        else if (!ehOResponsavel && os.LeadMechanicId is not null)
        {
            // Auxiliar. Pode apontar tempo ajudando — senão o ajudante para de trabalhar —, mas
            // nunca vira responsável: a responsabilidade é de quem responde pelo serviço.
            return Erros.Forbidden(
                "Auxiliar não assume a responsabilidade de uma OS. Peça ao responsável ou ao gerente.",
                CodigoDeTrocaDeResponsavel);
        }

        var pedido = new IniciarApontamento(os.TenantId, osId, usuarioId.Value, papel,
            Usuario.Nome(ctx), tipo.Value, body?.QuoteItemId);

        var r = retomando
            ? await apontamentos.RetomarAsync(pedido, ct)
            : await apontamentos.IniciarAsync(pedido, ct);

        if (!r.Ok) return Responder(r.Erro!);

        var resumo = await ResumoAsync(db, await RecarregarAsync(db, os.TenantId, osId, ct) ?? os, ctx, ct);
        return Results.Ok(new CronometroResposta(
            r.WorkLog!.Id,
            r.WorkLog.StartedAt,
            r.WorkLog.Minutes,
            r.FechadoAntes is { } fechado
                ? new FechouAnteriorDto(fechado.Id, r.FechadoAntesOsNumero, fechado.ServiceOrderId,
                    fechado.PauseReason?.ToString() ?? nameof(PauseReason.OtherJob), fechado.Minutes)
                : null,
            r.Transicao,
            r.Sugestao,
            resumo));
    }

    /// <summary>Tipo sugerido pelo status: em <c>CheckedIn</c> o natural é diagnóstico; no resto, serviço.</summary>
    private static WorkLogType TipoPadrao(ServiceOrderStatus status) => status switch
    {
        ServiceOrderStatus.CheckedIn or ServiceOrderStatus.Diagnosing => WorkLogType.Diagnosis,
        ServiceOrderStatus.Ready => WorkLogType.Rework,
        _ => WorkLogType.Work,
    };

    private static async Task<IResult> Pausar(Guid osId, PausarCronometroBody? body, AppDbContext db,
        IWorkLogService apontamentos, HttpContext ctx, CancellationToken ct)
    {
        var (os, erro) = await OsPermitidaAsync(db, ctx, osId, Permissoes.Execucao.Apontar, ct);
        if (erro is not null) return erro;

        var usuarioId = Usuario.UserId(ctx);
        if (usuarioId is null) return Erros.Unauthorized();

        var motivo = ExecucaoMapas.Enum<PauseReason>(body?.Motivo);
        if (motivo is null)
            return Erros.BadRequest($"Informe o motivo da pausa. Use: {ExecucaoMapas.Valores<PauseReason>()}.");

        var r = await apontamentos.PausarAsync(new PausarApontamento(os!.TenantId, osId, usuarioId.Value,
            motivo.Value, body?.Nota, Usuario.Nome(ctx)), ct);
        if (!r.Ok) return Responder(r.Erro!);

        var resumo = await ResumoAsync(db, await RecarregarAsync(db, os.TenantId, osId, ct) ?? os, ctx, ct);
        return Results.Ok(new CronometroResposta(r.WorkLog!.Id, r.WorkLog.StartedAt, r.WorkLog.Minutes,
            null, null, r.Sugestao, resumo));
    }

    private static async Task<IResult> ApontamentoManualRota(Guid osId, ApontamentoManualBody? body, AppDbContext db,
        IWorkLogService apontamentos, HttpContext ctx, CancellationToken ct)
    {
        var (os, erro) = await OsPermitidaAsync(db, ctx, osId, Permissoes.Execucao.ApontarManual, ct);
        if (erro is not null) return erro;

        var atorId = Usuario.UserId(ctx);
        if (atorId is null) return Erros.Unauthorized();

        var tipo = ExecucaoMapas.Enum<WorkLogType>(body?.Tipo) ?? WorkLogType.Work;
        if (body?.Inicio is null || body.Fim is null)
            return Erros.BadRequest("Informe o início e o fim do apontamento.");
        if (string.IsNullOrWhiteSpace(body.Nota))
            return Erros.BadRequest("Explique o lançamento manual na observação.");

        // Lançar para outra pessoa é prerrogativa de gerência: o mecânico só lança para si.
        var paraOutro = body.UsuarioId is { } outro && outro != atorId;
        if (paraOutro && !Permissoes.PodeTotal(ctx, Permissoes.Execucao.ApontarManual))
            return Erros.Forbidden("Só gerente ou dono pode lançar tempo para outra pessoa.");

        var r = await apontamentos.LancarManualAsync(new ApontamentoManual(
            os!.TenantId, osId, body.UsuarioId ?? atorId.Value, atorId.Value, Usuario.Nome(ctx),
            tipo, body.Inicio.Value, body.Fim.Value, body.Nota!, body.QuoteItemId), ct);

        if (!r.Ok) return Responder(r.Erro!);

        var nomes = await NomesDeUsuariosAsync(db, os.TenantId, [r.WorkLog!.UserId], ct);
        return Results.Ok(ExecucaoMapas.Apontamento(r.WorkLog, nomes.GetValueOrDefault(r.WorkLog.UserId), DateTime.UtcNow));
    }

    // ═════════════════════════════ itens ═════════════════════════════

    private static async Task<IResult> ExecucaoDeItem(Guid osId, Guid itemId, ExecucaoDeItemBody? body, AppDbContext db,
        PatioService patio, IWorkLogService apontamentos, HttpContext ctx, CancellationToken ct)
    {
        var (os, erro) = await OsPermitidaAsync(db, ctx, osId, Permissoes.Execucao.Apontar, ct);
        if (erro is not null) return erro;

        var r = await patio.AtualizarExecucaoDeItemAsync(os!.TenantId, osId, itemId, body?.Status, body?.Bloqueio,
            body?.MotivoSkip, body?.ExecutorId, Usuario.UserId(ctx), Usuario.Nome(ctx), ct);

        if (!r.Ok) return Responder(r.Erro!);

        var tempos = await apontamentos.DaOsAsync(os.TenantId, osId, ct);
        return Results.Ok(ExecucaoMapas.Item(r.Item!, tempos.PorItem.GetValueOrDefault(itemId)));
    }

    // ═════════════════════════════ pedidos de peça ═════════════════════════════

    private static async Task<IResult> PedidosDaOs(Guid osId, AppDbContext db, IPartRequestService pedidos,
        HttpContext ctx, CancellationToken ct)
    {
        var (os, erro) = await OsPermitidaAsync(db, ctx, osId, Permissoes.Os.Ver, ct);
        if (erro is not null) return erro;

        var lista = await pedidos.DaOsAsync(os!.TenantId, osId, ct);
        var nomes = await NomesDeUsuariosAsync(db, os.TenantId,
            lista.SelectMany(p => new[] { p.RequestedById, p.HandledById ?? Guid.Empty }), ct);

        return Results.Ok(lista.Select(p => ExecucaoMapas.Pedido(p, os.Number,
            nomes.GetValueOrDefault(p.RequestedById),
            p.HandledById is { } h ? nomes.GetValueOrDefault(h) : null)).ToList());
    }

    private static async Task<IResult> CriarPedido(Guid osId, NovoPedidoDePecaBody? body, AppDbContext db,
        IPartRequestService pedidos, HttpContext ctx, CancellationToken ct)
    {
        var (os, erro) = await OsPermitidaAsync(db, ctx, osId, Permissoes.Execucao.PedirPeca, ct);
        if (erro is not null) return erro;

        var usuarioId = Usuario.UserId(ctx);
        if (usuarioId is null) return Erros.Unauthorized();

        var urgencia = string.IsNullOrWhiteSpace(body?.Urgencia)
            ? PartRequestUrgency.Normal
            : ExecucaoMapas.Enum<PartRequestUrgency>(body!.Urgencia);
        if (urgencia is null)
            return Erros.BadRequest($"Urgência inválida. Use: {ExecucaoMapas.Valores<PartRequestUrgency>()}.");

        var r = await pedidos.CriarAsync(new NovoPedidoDePeca(
            os!.TenantId, osId, usuarioId.Value, Usuario.Papel(ctx), Usuario.Nome(ctx),
            body?.PecaId, body?.Descricao, body?.Quantidade ?? 1m, urgencia.Value,
            body?.QuoteItemId, body?.Previsao, body?.Nota), ct);

        if (!r.Ok) return Responder(r.Erro!);

        var nomes = await NomesDeUsuariosAsync(db, os.TenantId, [r.Pedido!.RequestedById], ct);
        var atualizada = await RecarregarAsync(db, os.TenantId, osId, ct) ?? os;
        var resumo = await ResumoAsync(db, atualizada, ctx, ct);

        return Results.Created($"/api/execucao/pedidos-peca/{r.Pedido.Id}", new PedidoDePecaResposta(
            ExecucaoMapas.Pedido(r.Pedido, os.Number, nomes.GetValueOrDefault(r.Pedido.RequestedById), null),
            r.Transicao, r.ApontamentoPausado, resumo));
    }

    private static async Task<IResult> FilaDePedidos(AppDbContext db, IPartRequestService pedidos, HttpContext ctx,
        CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Execucao.SepararPeca) is { } erro) return erro;

        var tenantId = Usuario.Tenant(ctx);
        var statusTexto = ctx.Request.Query["status"].FirstOrDefault();
        var status = string.IsNullOrWhiteSpace(statusTexto) ? null : ExecucaoMapas.Enum<PartRequestStatus>(statusTexto);
        if (!string.IsNullOrWhiteSpace(statusTexto) && status is null)
            return Erros.BadRequest($"Status inválido. Use: {ExecucaoMapas.Valores<PartRequestStatus>()}.");

        var osId = Guid.TryParse(ctx.Request.Query["osId"].FirstOrDefault(), out var o) ? o : (Guid?)null;
        var p = Paginacao.Ler(ctx.Request);

        var lista = await pedidos.FilaAsync(tenantId, status, osId, p.PageSize, ct);
        if (lista.Count == 0) return Results.Ok(Paginacao.Montar<PedidoDePecaDto>([], 0, p));

        var osIds = lista.Select(x => x.ServiceOrderId).Distinct().ToList();
        var ordens = await db.ServiceOrders.AsNoTracking()
            .Where(x => osIds.Contains(x.Id))
            .Select(x => new { x.Id, x.Number, x.VehicleId, x.CustomerId })
            .ToListAsync(ct);

        var veiculoIds = ordens.Select(x => x.VehicleId).Distinct().ToList();
        var veiculos = await db.Vehicles.AsNoTracking().Where(v => veiculoIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, ct);
        var clienteIds = ordens.Select(x => x.CustomerId).Distinct().ToList();
        var clientes = await db.Customers.AsNoTracking().Where(c => clienteIds.Contains(c.Id))
            .Select(c => new { c.Id, c.Name, c.TradeName })
            .ToListAsync(ct);

        var nomes = await NomesDeUsuariosAsync(db, tenantId,
            lista.SelectMany(x => new[] { x.RequestedById, x.HandledById ?? Guid.Empty }), ct);

        var itens = lista.Select(x =>
        {
            var os = ordens.FirstOrDefault(o => o.Id == x.ServiceOrderId);
            var veiculo = os is null ? null : veiculos.GetValueOrDefault(os.VehicleId);
            var cliente = os is null ? null : clientes.FirstOrDefault(c => c.Id == os.CustomerId);
            return ExecucaoMapas.Pedido(x, os?.Number, nomes.GetValueOrDefault(x.RequestedById),
                x.HandledById is { } h ? nomes.GetValueOrDefault(h) : null, veiculo,
                cliente is null ? null : (string.IsNullOrWhiteSpace(cliente.TradeName) ? cliente.Name : cliente.TradeName));
        }).ToList();

        return Results.Ok(Paginacao.Montar(itens, itens.Count, p));
    }

    private static async Task<IResult> AtualizarPedido(Guid id, AtualizarPedidoDePecaBody? body, AppDbContext db,
        IPartRequestService pedidos, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Execucao.SepararPeca) is { } semPermissao) return semPermissao;

        var tenantId = Usuario.Tenant(ctx);
        var atorId = Usuario.UserId(ctx);
        if (atorId is null) return Erros.Unauthorized();

        var status = ExecucaoMapas.Enum<PartRequestStatus>(body?.Status);
        if (status is null)
            return Erros.BadRequest($"Status inválido. Use: {ExecucaoMapas.Valores<PartRequestStatus>()}.");

        var r = await pedidos.AtualizarAsync(new AtualizacaoDePedido(tenantId, id, status.Value, atorId.Value,
            Usuario.Papel(ctx), Usuario.Nome(ctx), body?.Nota, body?.Previsao), ct);

        if (!r.Ok) return Responder(r.Erro!);

        var os = await RecarregarAsync(db, tenantId, r.Pedido!.ServiceOrderId, ct);
        var nomes = await NomesDeUsuariosAsync(db, tenantId,
            [r.Pedido.RequestedById, r.Pedido.HandledById ?? Guid.Empty], ct);

        return Results.Ok(new PedidoDePecaResposta(
            ExecucaoMapas.Pedido(r.Pedido, os?.Number, nomes.GetValueOrDefault(r.Pedido.RequestedById),
                r.Pedido.HandledById is { } h ? nomes.GetValueOrDefault(h) : null),
            r.Transicao, false,
            os is null ? null : await ResumoAsync(db, os, ctx, ct)));
    }

    // ═════════════════════════════ checklists ═════════════════════════════

    private static async Task<IResult> Checklists(Guid osId, AppDbContext db, IChecklistService checklists,
        HttpContext ctx, CancellationToken ct)
    {
        var (os, erro) = await OsPermitidaAsync(db, ctx, osId, Permissoes.Execucao.Checklist, ct);
        if (erro is not null) return erro;

        var lista = await checklists.DaOsAsync(os!.TenantId, osId, ct);
        return Results.Ok(lista.Select(ExecucaoMapas.Checklist).ToList());
    }

    private static async Task<IResult> ResponderChecklist(Guid osId, Guid templateId, Guid itemId,
        RespostaDeChecklistBody? body, AppDbContext db, IChecklistService checklists, HttpContext ctx, CancellationToken ct)
    {
        var (os, erro) = await OsPermitidaAsync(db, ctx, osId, Permissoes.Execucao.Checklist, ct);
        if (erro is not null) return erro;

        var estado = ExecucaoMapas.Enum<ChecklistState>(body?.Estado);
        if (estado is null)
            return Erros.BadRequest($"Estado inválido. Use: {ExecucaoMapas.Valores<ChecklistState>()}.");

        var r = await checklists.ResponderAsync(new RespostaDeChecklist(os!.TenantId, osId, templateId, itemId,
            estado.Value, Usuario.UserId(ctx), Usuario.Nome(ctx), body?.Nota, body?.TwiOk, body?.PressaoPsi), ct);

        if (!r.Ok) return Responder(r.Erro!);

        var item = await db.ChecklistItems.AsNoTracking().FirstOrDefaultAsync(i => i.Id == itemId && i.TenantId == os.TenantId, ct);
        var lista = await checklists.DaOsAsync(os.TenantId, osId, ct);
        var doTemplate = lista.FirstOrDefault(c => c.Template.Id == templateId);

        return Results.Ok(new RespostaDeChecklistResposta(
            ExecucaoMapas.ItemDeChecklist(item!, r.Resultado),
            r.PodeAdicionarAoOrcamento,
            doTemplate?.Progresso ?? "0/0"));
    }

    private static async Task<IResult> AdicionarAoOrcamento(Guid osId, Guid resultadoId, AdicionarAoOrcamentoBody? body,
        AppDbContext db, IChecklistService checklists, QuoteService orcamentos, HttpContext ctx, CancellationToken ct)
    {
        // API §9: esta é a única rota do módulo que exige `orcamento.editar` — quem cria item no
        // orçamento é o orçamento, mesmo quando o gatilho é o checklist.
        var (os, erro) = await OsPermitidaAsync(db, ctx, osId, Permissoes.Orcamento.Editar, ct);
        if (erro is not null) return erro;

        // O ORÇAMENTO NASCE AQUI SE AINDA NÃO EXISTE, e é por isso que esta chamada está no
        // ENDPOINT e não no `ChecklistService`.
        //
        // Até 13/12/2026 o serviço respondia "Esta OS ainda não tem orçamento. Abra o orçamento
        // antes de adicionar o achado do checklist." — e não havia como abrir: a tela do orçamento
        // de uma OS nova também estava vazia (ver `OrcamentoEndpoints.AceitaEdicao`). O mecânico
        // marcava "Atenção" no nível do óleo, o botão liberava, e o clique dava num beco.
        //
        // O resto do sistema nunca exigiu isso: `QuoteService.GarantirAsync` cria a versão 1 ao
        // adicionar o primeiro item, e é o que acontece quando a recepção digita no editor. O
        // checklist era o único lugar mais severo que os outros, sem motivo.
        //
        // Por que no endpoint: `ChecklistService` é do módulo `execucao` e fala com o orçamento por
        // SQL, pela `ExecucaoBridge` (PLANO §3). Criar a linha lá seria reescrever `NovaQuote` em
        // SQL cru, com as sete colunas de dinheiro e o índice único de versão. Aqui na API os dois
        // módulos são visíveis, e `CriarAsync` é o código já testado que faz isso.
        var temOrcamento = await db.Quotes.AsNoTracking()
            .AnyAsync(q => q.TenantId == os!.TenantId && q.ServiceOrderId == osId
                           && q.Status != QuoteStatus.Superseded, ct);
        if (!temOrcamento)
        {
            // `Estimativa` segue a regra de `GarantirAsync`: antes de o carro chegar é estimativa
            // (RN-19). No checklist o carro está no pátio, então na prática é sempre `false` — mas
            // a regra fica escrita uma vez só, e não duas que podem divergir.
            var estimativa = os!.Status is ServiceOrderStatus.Contact or ServiceOrderStatus.Scheduled;
            var (_, _, falha) = await orcamentos.CriarAsync(new QuoteService.CriarOrcamento(
                os.TenantId, osId, estimativa, Usuario.UserId(ctx), Usuario.Nome(ctx)), ct);
            if (falha is not null) return Erros.Conflict(falha.Mensagem, falha.Code);
        }

        var r = await checklists.AdicionarAoOrcamentoAsync(new AdicionarAoOrcamento(
            os!.TenantId, osId, resultadoId, Usuario.UserId(ctx), Usuario.Nome(ctx),
            body?.ServicoDoCatalogoId, body?.Quantidade), ct);

        if (!r.Ok) return Responder(r.Erro!);

        var item = await db.ChecklistItems.AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == r.Resultado!.ChecklistItemId && i.TenantId == os.TenantId, ct);
        var lista = await checklists.DaOsAsync(os.TenantId, osId, ct);
        var doTemplate = lista.FirstOrDefault(c => c.Template.Id == r.Resultado!.ChecklistTemplateId);

        return Results.Ok(new RespostaDeChecklistResposta(
            ExecucaoMapas.ItemDeChecklist(item!, r.Resultado),
            false,
            doTemplate?.Progresso ?? "0/0"));
    }

    // ═════════════════════════════ marcar pronto ═════════════════════════════

    private static async Task<IResult> MarcarPronto(Guid osId, MarcarProntoBody? body, AppDbContext db,
        IReadyService pronto, HttpContext ctx, CancellationToken ct)
    {
        // NIVEIS §3.3 — autonomia: o nível pode dispensar a conferência de outra pessoa, que neste
        // sistema é concretamente "só o mecânico RESPONSÁVEL fecha a OS". Quem não tem a autonomia
        // (ou está com o módulo desligado) continua com a regra de hoje, letra por letra.
        //
        // A leitura vai como FUNÇÃO e não como valor: ela só é cobrada dentro do modo "p" (mecânico),
        // que é o único em que o vínculo com o responsável existe. Dono, gerente e quem não tem a
        // permissão nem chegam a consultar nível — e ninguém paga consulta antes do 403.
        var (os, erro) = await OsPermitidaAsync(db, ctx, osId, Permissoes.Execucao.MarcarPronto, ct,
            exigirResponsavel: true,
            autonomiaDeNivel: () => pronto.AutonomiaAsync(Usuario.Tenant(ctx), Usuario.UserId(ctx), ct));
        if (erro is not null) return erro;

        var r = await pronto.MarcarProntoAsync(new PedidoDePronto(os!.TenantId, osId, Usuario.UserId(ctx),
            Usuario.Papel(ctx), Usuario.Nome(ctx), body?.MarcarTodosComoExecutados ?? false, body?.RowVersion), ct);

        if (!r.Ok) return Responder(r.Erro!);

        var resumo = await ResumoAsync(db, r.Os!, ctx, ct);
        return Results.Ok(new MarcarProntoResposta(resumo, r.ItensConcluidos, r.CronometrosFechados));
    }

    // ═════════════════════════════ apoio ═════════════════════════════

    /// <summary>
    /// Carrega a OS e resolve o modo da permissão (REQUISITOS §3). O modo <c>p</c> (mecânico,
    /// auxiliar) exige ser o responsável — ou a OS não ter responsável, que é o carro que ninguém
    /// pegou ainda; <paramref name="exigirResponsavel"/> fecha essa brecha onde o documento diz
    /// "p (responsável)" (marcar pronto). O modo <c>L</c> (Financeiro, Estoquista) só lê.
    ///
    /// <para>
    /// <paramref name="autonomiaDeNivel"/> existe para UM caso e só: a autonomia do nível em "marcar
    /// Pronto" (NIVEIS §3.3). Ela dispensa o vínculo com o RESPONSÁVEL, nunca a permissão — um papel
    /// sem <c>execucao.marcar_pronto</c> continua recebendo 403 na linha do <c>modo</c> acima, porque
    /// nível é autonomia dentro do papel e não papel novo. É <c>Func</c> para ser consultada apenas
    /// dentro do modo <c>p</c>: nos outros a resposta não mudaria nada.
    /// </para>
    /// </summary>
    /// <summary>Papéis que podem RESPONDER por uma OS. Auxiliar ajuda; responsável, não.</summary>
    private static bool PodeSerResponsavel(UserRole? papel) =>
        papel is UserRole.Owner or UserRole.Manager or UserRole.Mechanic;

    /// <summary>Código do conflito de responsabilidade — é por ele que a tela sabe o que perguntar.</summary>
    private const string CodigoDeTrocaDeResponsavel = "responsavel_diferente";

    /// <param name="permitirOutroResponsavel">
    /// Não recusa de cara quando a OS é de outra pessoa: quem chama vai tratar o caso (oferecer
    /// assumir, por exemplo). Só o cronômetro usa isto — o resto continua parando aqui.
    /// </param>
    private static async Task<(ServiceOrder? Os, IResult? Erro)> OsPermitidaAsync(AppDbContext db, HttpContext ctx,
        Guid osId, string chave, CancellationToken ct, bool exigirResponsavel = false,
        Func<Task<AutonomiaDePronto>>? autonomiaDeNivel = null, bool permitirOutroResponsavel = false)
    {
        var papel = Usuario.Papel(ctx);
        if (papel is null) return (null, Erros.Unauthorized());

        var modo = Permissoes.ModoDe(papel.Value, chave);
        if (modo == Permissoes.Modo.Nenhum) return (null, Erros.Forbidden());

        var escrevendo = !HttpMethods.IsGet(ctx.Request.Method);
        if (modo == Permissoes.Modo.Leitura && escrevendo) return (null, Erros.Forbidden());

        if (modo == Permissoes.Modo.Flag)
        {
            var settings = await db.TenantSettings.AsNoTracking()
                .FirstOrDefaultAsync(s => s.TenantId == Usuario.Tenant(ctx), ct);
            if (settings is null || !Permissoes.FlagAtiva(chave, settings)) return (null, Erros.Forbidden());
        }

        var tenantId = Usuario.Tenant(ctx);
        var os = await db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return (null, Erros.NotFound("OS não encontrada."));

        if (modo == Permissoes.Modo.Proprio)
        {
            var usuarioId = Usuario.UserId(ctx);
            var ehResponsavel = usuarioId is not null && os.LeadMechanicId == usuarioId;
            var semResponsavel = os.LeadMechanicId is null;

            if (!ehResponsavel && (exigirResponsavel || !semResponsavel) && !permitirOutroResponsavel)
            {
                // Última pergunta antes do 403: o nível desta pessoa dispensa a conferência de outra?
                var autonomia = autonomiaDeNivel is null
                    ? AutonomiaDePronto.Nenhuma
                    : await autonomiaDeNivel();

                if (!autonomia.SemConferencia)
                    return (null, Erros.Forbidden(exigirResponsavel
                        ? "Só o mecânico responsável pela OS pode fazer isto."
                        : "Esta OS está atribuída a outra pessoa."));
            }
        }

        return (os, null);
    }

    /// <summary>Traduz o erro de negócio do serviço na resposta HTTP de API §0.</summary>
    private static IResult Responder(ExecucaoErro erro)
    {
        if (erro.NaoEncontrado) return Erros.NotFound(erro.Mensagem, erro.Code);
        if (erro.SemPermissao) return Erros.Forbidden(erro.Mensagem, erro.Code);
        if (erro.Code == ExecucaoErro.Codigos.TransicaoInvalida)
            return Results.Conflict(new { error = erro.Mensagem, code = erro.Code, motivos = erro.Motivos ?? [] });
        if (erro.Code == ExecucaoErro.Codigos.ConflitoEdicao) return Erros.ConflitoEdicao();
        return Erros.BadRequest(erro.Mensagem, erro.Code);
    }

    private static Task<ServiceOrder?> RecarregarAsync(AppDbContext db, Guid tenantId, Guid osId, CancellationToken ct) =>
        db.ServiceOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);

    /// <summary>Resumo da OS no formato de API §0, com a máscara de telefone que o papel permite.</summary>
    private static async Task<OsDtos.OsResumo> ResumoAsync(AppDbContext db, ServiceOrder os, HttpContext ctx,
        CancellationToken ct)
    {
        var cliente = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == os.CustomerId, ct);
        var veiculo = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.Id == os.VehicleId, ct);
        var mecanico = os.LeadMechanicId is null
            ? null
            : await db.AppUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Id == os.LeadMechanicId, ct);
        var telefone = await PodeVerTelefoneAsync(db, ctx, ct);
        return OsDtos.OsMapas.Resumo(os, cliente, veiculo, mecanico, telefone, RowVersion(db, os));
    }

    private static uint? RowVersion(AppDbContext db, ServiceOrder os)
    {
        if (!db.Database.IsNpgsql()) return null;
        try
        {
            return db.Entry(os).Property<uint>("xmin").CurrentValue;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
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

    private static async Task<Dictionary<Guid, string>> NomesDeUsuariosAsync(AppDbContext db, Guid tenantId,
        IEnumerable<Guid> ids, CancellationToken ct)
    {
        var lista = ids.Where(id => id != Guid.Empty).Distinct().ToList();
        if (lista.Count == 0) return [];
        return await db.AppUsers.AsNoTracking()
            .Where(u => u.TenantId == tenantId && lista.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Name, ct);
    }
}
