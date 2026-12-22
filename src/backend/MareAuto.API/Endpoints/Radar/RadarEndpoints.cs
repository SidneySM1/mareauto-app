using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Messaging;
using MareAuto.Infrastructure.Services.Niveis;
using MareAuto.Infrastructure.Services.Radar;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Radar;

/// <summary>
/// <c>/api/radar</c> (API §14; TELAS §3.11 e §5; RAD-01 a RAD-07) — a fila de sugestões e as quatro
/// decisões que se tomam sobre cada uma: Match, pular, adiar e "não se aplica".
///
/// Três coisas que estas rotas sustentam e que não são óbvias no contrato:
/// <list type="number">
///   <item><b>A fila é POR USUÁRIO.</b> Mesma oficina, mesma data, ordens diferentes: Críticas na
///   frente e o resto embaralhado com semente <c>usuário + dia</c>. Duas pessoas trabalhando o deck
///   ao mesmo tempo não disputam o mesmo cartão, e "pular" só vale para quem pulou.</item>
///   <item><b>O refil acontece na LEITURA.</b> Abrir <c>/radar</c> com menos de 10 na fila gera até
///   10 na hora, com texto de template (a IA melhora depois, no worker). Quem chega às 17h não pode
///   encontrar uma tela vazia porque o lote das 03:00 já foi todo consumido.</item>
///   <item><b>Nada decide sozinho.</b> Toda rota de escrita exige <c>radar.ver</c>/<c>radar.match</c>
///   e revalida no servidor; o Match é o único caminho que fala com o cliente, e só com a mensagem
///   que uma pessoa aprovou.</item>
/// </list>
/// </summary>
public sealed class RadarEndpoints : IEndpointModule
{
    /// <summary>Tamanho padrão da página do deck (API §14: <c>limite=10</c>).</summary>
    private const int LimitePadrao = 10;
    private const int LimiteMaximo = 30;

    /// <summary>Teto de exibições que um POST em lote pode somar (defesa contra cliente maluco).</summary>
    private const int MaximoDeExibicoesPorChamada = 20;

    /// <summary>Quantas OS e mensagens o painel lateral mostra (TELAS §5.1).</summary>
    private const int UltimasOsDoPainel = 5;
    private const int UltimasMensagensDoPainel = 5;
    private const int SugestoesAnterioresDoPainel = 5;

    /// <summary>Quantas sugestões a aba Radar da ficha do veículo mostra.</summary>
    private const int SugestoesDaFichaDoVeiculo = 20;

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/radar")
            .WithTags("Radar")
            .RequireAuthorization();

        g.MapGet("/fila", Fila);
        g.MapGet("/sugestoes/{id:guid}", Detalhe);
        g.MapGet("/veiculos/{veiculoId:guid}/sugestoes", DoVeiculo);
        g.MapPost("/sugestoes/{id:guid}/exibida", Exibida);
        g.MapGet("/sugestoes/{id:guid}/previa", Previa);
        g.MapPost("/sugestoes/{id:guid}/regenerar", Regenerar).RequireRateLimiting(LimiteDeRequisicoes.Ia);
        g.MapPost("/sugestoes/{id:guid}/match", Match);
        g.MapPost("/sugestoes/{id:guid}/pular", Pular);
        g.MapPost("/sugestoes/{id:guid}/adiar", Adiar);
        g.MapPost("/sugestoes/{id:guid}/nao-se-aplica", NaoSeAplica);
        g.MapPost("/sugestoes/{id:guid}/desfazer", Desfazer);
        g.MapPost("/gerar", Gerar).RequireRateLimiting(LimiteDeRequisicoes.Ia);
        g.MapGet("/metricas", Metricas);
        g.MapGet("/regras/alertas", AlertasDeRegra);
    }

    // ───────────────────────── Fila ─────────────────────────

    /// <summary>
    /// <c>GET /api/radar/fila?cursor=&amp;limite=10&amp;incluirPuladas=false&amp;prioridade=&amp;sinal=</c>
    /// — os cartões na ordem deste usuário, com os contadores do cabeçalho e as duas flags que o
    /// deck mostra como banner (sem canal de WhatsApp para o cliente, IA indisponível).
    /// </summary>
    private static async Task<IResult> Fila(HttpContext ctx, AppDbContext db, RadarQueueService fila,
        RadarGenerator gerador, RadarTextService textos, RoteadorDeWhatsApp roteador, ITierReader selos,
        IFileStorage storage, CancellationToken ct)
    {
        if (await RadarAcesso.ExigirAsync(ctx, db, Permissoes.Radar.Ver, ct) is { } erro) return erro;

        var tenantId = Usuario.Tenant(ctx);
        var usuarioId = Usuario.UserId(ctx);
        var (hoje, inicioDoDia) = await DiaLocalAsync(db, tenantId, ct);

        var filtro = new RadarFiltroDaFila(
            Prioridade(ctx.Request.Query["prioridade"]),
            Sinal(ctx.Request.Query["sinal"]),
            ctx.Request.Query["incluirPuladas"] == "true");

        var limite = int.TryParse(ctx.Request.Query["limite"], out var l) ? Math.Clamp(l, 1, LimiteMaximo) : LimitePadrao;

        var itens = await fila.FilaAsync(tenantId, usuarioId, filtro, hoje, ct);

        // Refil (DOMINIO §5.4 item 4): a fila visível caiu abaixo de 10 e tem gente na tela. Sem IA,
        // para a resposta não ficar presa a um provedor externo — o worker melhora os textos depois.
        if (!filtro.IncluirPuladas && itens.Count < RadarGenerator.MinimoNaFila)
        {
            var refil = await gerador.RefilarAsync(tenantId, ct);
            if (refil.Geradas > 0)
                itens = await fila.FilaAsync(tenantId, usuarioId, filtro, hoje, ct);
        }

        var pagina = Paginar(itens, ctx.Request.Query["cursor"], limite, out var proximoCursor);
        var cartoes = await CartoesAsync(db, selos, tenantId, pagina, usuarioId, storage, ct);
        var contadores = await fila.ContadoresAsync(tenantId, usuarioId, inicioDoDia, ct);

        var status = await CanalDoClienteAsync(roteador, tenantId, ct);

        return Results.Ok(new FilaDoRadar(
            cartoes, proximoCursor,
            contadores.TotalHoje, contadores.VistosHoje, contadores.MatchesHoje, contadores.PuladasHoje,
            status, textos.IaDisponivel(tenantId)));
    }

    /// <summary>
    /// <c>GET /api/radar/sugestoes/{id}</c> — cartão + painel lateral (últimas 5 OS, plano completo,
    /// últimas mensagens e sugestões anteriores do mesmo veículo).
    /// </summary>
    private static async Task<IResult> Detalhe(HttpContext ctx, Guid id, AppDbContext db, ITierReader selos,
        IFileStorage storage, CancellationToken ct)
    {
        if (await RadarAcesso.ExigirAsync(ctx, db, Permissoes.Radar.Ver, ct) is { } erro) return erro;

        var sugestao = await db.RadarSuggestions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);
        if (sugestao is null) return Erros.NotFound("Sugestão não encontrada.");

        var cartao = (await CartoesAsync(db, selos, Usuario.Tenant(ctx), [sugestao], Usuario.UserId(ctx), storage, ct)).Single();

        var ultimasOs = await db.ServiceOrders.AsNoTracking()
            .Where(o => o.VehicleId == sugestao.VehicleId)
            .OrderByDescending(o => o.DeliveredAt ?? o.CreatedAt)
            .Take(UltimasOsDoPainel)
            .ToListAsync(ct);

        var planos = await db.MaintenancePlans.AsNoTracking()
            .Where(p => p.VehicleId == sugestao.VehicleId)
            .ToListAsync(ct);

        var tipos = await db.MaintenanceTypes.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Name, ct);

        var mensagens = await db.OutboxMessages.AsNoTracking()
            .Where(m => m.CustomerId == sugestao.CustomerId)
            .OrderByDescending(m => m.CreatedAt)
            .Take(UltimasMensagensDoPainel)
            .ToListAsync(ct);

        var anteriores = await db.RadarSuggestions.AsNoTracking()
            .Where(s => s.VehicleId == sugestao.VehicleId && s.Id != sugestao.Id)
            .OrderByDescending(s => s.GeneratedAt)
            .Take(SugestoesAnterioresDoPainel)
            .ToListAsync(ct);

        return Results.Ok(new DetalheDoRadar(
            cartao,
            ultimasOs.Select(RadarMapas.Historico).ToList(),
            planos
                .OrderBy(p => p.Status == PlanStatus.Overdue ? 0 : p.Status == PlanStatus.DueSoon ? 1 : 2)
                .ThenBy(p => tipos.GetValueOrDefault(p.MaintenanceTypeId))
                .Select(p => RadarMapas.Plano(p, tipos.GetValueOrDefault(p.MaintenanceTypeId) ?? "Item"))
                .ToList(),
            mensagens.Select(RadarMapas.Mensagem).ToList(),
            anteriores.Select(RadarMapas.Anterior).ToList()));
    }

    /// <summary>
    /// <c>GET /api/radar/veiculos/{veiculoId}/sugestoes</c> — o histórico de Radar DAQUELE veículo,
    /// que é o que a aba "Radar" da ficha mostra.
    /// </summary>
    /// <remarks>
    /// A aba existia desde a Onda 1 como <c>EmptyState</c> fixo dizendo "aparece aqui quando o
    /// módulo Radar estiver ligado" — e continuava dizendo isso com o módulo ligado e o veículo
    /// com sugestão viva na fila (12/12/2026). Faltava a rota: o painel do deck já lia o histórico
    /// por veículo, mas só a partir de UMA sugestão, e a ficha não tem sugestão de onde partir.
    ///
    /// Devolve TODOS os estados, não só os vivos: a pergunta que a ficha responde é "o que o Radar
    /// já falou deste carro", e "sugerimos e o cliente recusou" é parte da resposta.
    /// </remarks>
    private static async Task<IResult> DoVeiculo(HttpContext ctx, Guid veiculoId, AppDbContext db, CancellationToken ct)
    {
        if (await RadarAcesso.ExigirAsync(ctx, db, Permissoes.Radar.Ver, ct) is { } erro) return erro;

        var existe = await db.Vehicles.AsNoTracking().AnyAsync(v => v.Id == veiculoId, ct);
        if (!existe) return Erros.NotFound("Veículo não encontrado.");

        var sugestoes = await db.RadarSuggestions.AsNoTracking()
            .Where(s => s.VehicleId == veiculoId)
            .OrderByDescending(s => s.GeneratedAt)
            .Take(SugestoesDaFichaDoVeiculo)
            .ToListAsync(ct);

        return Results.Ok(sugestoes.Select(RadarMapas.Anterior).ToList());
    }

    /// <summary><c>POST /api/radar/sugestoes/{id}/exibida</c> — contador de exibição, em lote.</summary>
    private static async Task<IResult> Exibida(HttpContext ctx, Guid id, ExibidaRequest? corpo, AppDbContext db,
        RadarQueueService fila, CancellationToken ct)
    {
        if (await RadarAcesso.ExigirAsync(ctx, db, Permissoes.Radar.Ver, ct) is { } erro) return erro;

        var vezes = Math.Clamp(corpo?.Vezes ?? 1, 1, MaximoDeExibicoesPorChamada);
        var ok = await fila.RegistrarExibicaoAsync(Usuario.Tenant(ctx), id, vezes, ct);

        return ok ? Results.NoContent() : Erros.NotFound("Sugestão não encontrada.");
    }

    // ───────────────────────── Match ─────────────────────────

    /// <summary><c>GET /api/radar/sugestoes/{id}/previa</c> — o que o MatchSheet mostra.</summary>
    private static async Task<IResult> Previa(HttpContext ctx, Guid id, AppDbContext db, RadarMatchService match,
        CancellationToken ct)
    {
        if (await RadarAcesso.ExigirAsync(ctx, db, Permissoes.Radar.Match, ct) is { } erro) return erro;

        var previa = await match.PreviaAsync(Usuario.Tenant(ctx), id, ct);
        if (previa is null) return Erros.NotFound("Sugestão não encontrada.");

        var telefoneCompleto = Permissoes.Pode(ctx, Permissoes.Clientes.TelefoneCompleto);

        return Results.Ok(new PreviaDoRadar(
            previa.Mensagem,
            previa.RodapeDeOptOut,
            RadarMapas.Destinatario(previa.Cliente, telefoneCompleto),
            previa.AgendadaPara,
            previa.Servicos.Select(s => new ServicoDoRadar(s.Id, s.Nome, s.Preco)).ToList(),
            RadarMatchService.FilasPermitidas.Select(f => f.ToString()).ToList(),
            previa.FilaPadrao,
            previa.Responsaveis
                .Select(r => new ResponsavelDaPrevia(r.Id, r.Nome, r.Papel, Rotulos.Papel(r.Papel)))
                .ToList(),
            previa.Modelos.Select(m => new ModeloDaPrevia(m.Id, m.Nome, m.Corpo)).ToList(),
            previa.Bloqueios,
            previa.Enviavel,
            RadarSuggestion.TamanhoMensagemFinal,
            previa.OsAbertaId,
            previa.OsAbertaNumero));
    }

    /// <summary>
    /// <c>POST /api/radar/sugestoes/{id}/regenerar</c> — IA-R2 (IA.md §3). Falha devolve 200 com
    /// <c>ok:false</c> e o texto ANTERIOR: a tela avisa "não deu para regenerar agora" e a pessoa
    /// segue com o que tinha. Perder a edição por causa de um 502 seria pior que não ter o botão.
    /// </summary>
    private static async Task<IResult> Regenerar(HttpContext ctx, Guid id, RegenerarRequest? corpo, AppDbContext db,
        RadarMatchService match, CancellationToken ct)
    {
        if (await RadarAcesso.ExigirAsync(ctx, db, Permissoes.Radar.Match, ct) is { } erro) return erro;

        var tom = corpo?.Tom ?? RadarTextService.Tons[0];
        var resultado = await match.RegenerarAsync(Usuario.Tenant(ctx), id, tom, corpo?.MensagemAtual, ct);

        if (resultado.ErrorCode == "nao_encontrado") return Erros.NotFound("Sugestão não encontrada.");

        return Results.Ok(new RegenerarResponse(resultado.Ok, resultado.Mensagem,
            resultado.Ok ? null : "Não deu para regenerar agora. O texto anterior foi mantido."));
    }

    /// <summary>
    /// <c>POST /api/radar/sugestoes/{id}/match</c> — abre a OS em Contato, enfileira a mensagem e
    /// marca a sugestão, tudo numa transação. Revalida tudo no servidor (DOMINIO §5.5).
    /// </summary>
    private static async Task<IResult> Match(HttpContext ctx, Guid id, MatchRequest corpo, AppDbContext db,
        RadarMatchService servico, IFileStorage storage, CancellationToken ct)
    {
        if (await RadarAcesso.ExigirAsync(ctx, db, Permissoes.Radar.Match, ct) is { } erro) return erro;

        if (corpo.FilaPapel is { } fila && !RadarMatchService.FilasPermitidas.Contains(fila))
            return Erros.BadRequest("A fila do atendimento precisa ser Recepção ou Comercial.", Erros.Codigos.PapelNaoPermitido);

        var resultado = await servico.MatchAsync(new RadarPedidoDeMatch(
            Usuario.Tenant(ctx),
            id,
            corpo.Mensagem,
            corpo.ServicoIds,
            corpo.FilaPapel,
            corpo.ResponsavelId,
            corpo.EnviarMensagem,
            corpo.Agendamento is { } a ? new RadarAgendamentoDoMatch(a.Data, a.Hora, a.Minutos, a.BaiaId, a.MecanicoId) : null,
            Usuario.UserId(ctx),
            Usuario.Nome(ctx),
            Usuario.Papel(ctx)), ct);

        if (!resultado.Ok || resultado.Sugestao is null || resultado.Os is null)
        {
            var falha = resultado.Erro!;
            return falha.Code switch
            {
                "nao_encontrado" => Erros.NotFound(falha.Mensagem),
                RadarAcesso.CodigoMensagemLonga => Erros.BadRequest(falha.Mensagem, RadarAcesso.CodigoMensagemLonga),
                RadarAcesso.CodigoSugestaoInvalida => RadarAcesso.SugestaoInvalida(falha.Mensagem, falha.Motivo ?? "invalida", falha.OsId, falha.OsNumero),
                Erros.Codigos.OsNaoDisponivel => Results.Json(new { error = falha.Mensagem, code = Erros.Codigos.OsNaoDisponivel }, statusCode: StatusCodes.Status503ServiceUnavailable),
                _ => Erros.Conflict(falha.Mensagem, falha.Code),
            };
        }

        var os = resultado.Os;
        var veiculo = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.Id == os.VehicleId, ct);
        var cliente = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == os.CustomerId, ct);

        var resposta = new MatchResponse(
            new OsDoMatch(os.Id, os.Number, os.Status, Rotulos.Status(os.Status), os.Origin, os.QueueRole,
                os.AssignedAgentId, RadarMapas.Veiculo(veiculo, ImagemDoCarro.Url(storage, veiculo)), RadarMapas.Cliente(cliente, 0, null),
                os.UpdatedAt ?? os.CreatedAt),
            resultado.Mensagem is { } m ? new MensagemDoMatch(m.Id, m.Status, m.ScheduledFor) : null,
            new SugestaoDoMatch(resultado.Sugestao.Id, resultado.Sugestao.Status),
            os.QueueRole is { } papel ? [papel.ToString()] : [],
            resultado.AgendamentoId,
            resultado.Avisos);

        return Results.Created($"/api/os/{os.Id}", resposta);
    }

    // ───────────────────────── Pular / Adiar / Não se aplica ─────────────────────────

    private static async Task<IResult> Pular(HttpContext ctx, Guid id, AppDbContext db, RadarQueueService fila,
        CancellationToken ct)
    {
        if (await RadarAcesso.ExigirAsync(ctx, db, Permissoes.Radar.Ver, ct) is { } erro) return erro;

        if (Usuario.UserId(ctx) is not { } usuarioId)
            return Erros.Unauthorized();

        var decisao = await fila.PularAsync(Usuario.Tenant(ctx), id, usuarioId, ct);
        return Responder(decisao);
    }

    private static async Task<IResult> Adiar(HttpContext ctx, Guid id, AdiarRequest corpo, AppDbContext db,
        RadarQueueService fila, CancellationToken ct)
    {
        if (await RadarAcesso.ExigirAsync(ctx, db, Permissoes.Radar.Ver, ct) is { } erro) return erro;

        if (!RadarQueueService.DiasParaAdiar.Contains(corpo.Dias))
            return Erros.BadRequest("Adiar aceita 7, 30 ou 90 dias.");

        var decisao = await fila.AdiarAsync(Usuario.Tenant(ctx), id, corpo.Dias, Usuario.UserId(ctx), ct);
        return Responder(decisao);
    }

    private static async Task<IResult> NaoSeAplica(HttpContext ctx, Guid id, NaoSeAplicaRequest corpo, AppDbContext db,
        RadarQueueService fila, CancellationToken ct)
    {
        if (await RadarAcesso.ExigirAsync(ctx, db, Permissoes.Radar.Ver, ct) is { } erro) return erro;

        if (corpo.Motivo == NotApplicableReason.Other && string.IsNullOrWhiteSpace(corpo.Detalhe))
            return Erros.Validacao(new Dictionary<string, string> { ["detalhe"] = "Diga o motivo em poucas palavras." });

        var registros = corpo.Registros?
            .Select(r => new RadarRegistroDeclarado(r.TipoId, r.Data, r.Km))
            .ToList();

        var decisao = await fila.NaoSeAplicaAsync(Usuario.Tenant(ctx), id, corpo.Motivo, corpo.Detalhe, registros,
            Usuario.UserId(ctx), Usuario.Nome(ctx), ct);

        return Responder(decisao);
    }

    /// <summary><c>POST /sugestoes/{id}/desfazer</c> — janela curta do toast; Match não se desfaz aqui.</summary>
    private static async Task<IResult> Desfazer(HttpContext ctx, Guid id, AppDbContext db, RadarQueueService fila,
        CancellationToken ct)
    {
        if (await RadarAcesso.ExigirAsync(ctx, db, Permissoes.Radar.Ver, ct) is { } erro) return erro;

        var decisao = await fila.DesfazerAsync(Usuario.Tenant(ctx), id, Usuario.UserId(ctx), ct);
        return Responder(decisao);
    }

    // ───────────────────────── Gerar mais / métricas / regras ─────────────────────────

    /// <summary>
    /// <c>POST /api/radar/gerar</c> — "Gerar mais sugestões agora" (Dono/Gerente), até 3×/dia.
    /// O teto é contado pelos <c>ActivityLog</c> de lote COM ator do dia: lote de worker não conta.
    /// </summary>
    private static async Task<IResult> Gerar(HttpContext ctx, AppDbContext db, RadarGenerator gerador,
        CancellationToken ct)
    {
        if (await RadarAcesso.ExigirAsync(ctx, db, Permissoes.Radar.GerarMais, ct) is { } erro) return erro;

        var tenantId = Usuario.Tenant(ctx);
        var (_, inicioDoDia) = await DiaLocalAsync(db, tenantId, ct);

        var jaFeitas = await gerador.GeracoesManuaisDeHojeAsync(tenantId, inicioDoDia, ct);
        if (jaFeitas >= RadarGenerator.GeracoesManuaisPorDia)
            return Results.Json(
                new
                {
                    error = $"Você já gerou sugestões {RadarGenerator.GeracoesManuaisPorDia} vezes hoje. O próximo lote automático sai às 03:00.",
                    code = RadarAcesso.CodigoLimiteDeGeracao,
                },
                statusCode: StatusCodes.Status429TooManyRequests);

        var settings = await db.TenantSettings.AsNoTracking().FirstOrDefaultAsync(ct);
        var limite = settings?.RadarDailyLimit ?? 30;

        var lote = await gerador.GerarAsync(tenantId, limite, usarIa: true,
            Usuario.UserId(ctx), Usuario.Nome(ctx), recalcularPlano: true, ct);

        return Results.Ok(new GerarResponse(lote.Geradas, lote.Criticas,
            Math.Max(RadarGenerator.GeracoesManuaisPorDia - (jaFeitas + 1), 0)));
    }

    /// <summary>
    /// <c>GET /api/radar/metricas?de=&amp;ate=</c> — o funil (DOMINIO §5.6; RAD-07). Acessível a quem
    /// tem relatório gerencial e ao Comercial, que é quem trabalha a fila.
    /// </summary>
    private static async Task<IResult> Metricas(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (await RadarAcesso.ExigirModuloAsync(db, ct) is { } desligado) return desligado;

        if (!Permissoes.Pode(ctx, Permissoes.Relatorios.Gerencial) && Usuario.Papel(ctx) != UserRole.Sales)
            return Erros.Forbidden();

        var (hoje, _) = await DiaLocalAsync(db, Usuario.Tenant(ctx), ct);
        var de = DateOnly.TryParse(ctx.Request.Query["de"], out var d) ? d : hoje.AddDays(-30);
        var ate = DateOnly.TryParse(ctx.Request.Query["ate"], out var a) ? a : hoje;

        var inicio = de.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var fim = ate.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

        var sugestoes = await db.RadarSuggestions.AsNoTracking()
            .Where(s => s.GeneratedAt >= inicio && s.GeneratedAt < fim)
            .Select(s => new
            {
                s.Id,
                s.Status,
                s.ShownCount,
                s.SkippedByUserIds,
                s.SignalsJson,
                s.DecidedById,
                s.ServiceOrderId,
            })
            .ToListAsync(ct);

        var osIds = sugestoes.Where(s => s.ServiceOrderId is not null).Select(s => s.ServiceOrderId!.Value).ToList();
        var ordens = await db.ServiceOrders.AsNoTracking()
            .Where(o => osIds.Contains(o.Id))
            .Select(o => new { o.Id, o.Status, o.CustomerRepliedAt, o.Total })
            .ToDictionaryAsync(o => o.Id, ct);

        var usuarios = await db.AppUsers.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.Name, ct);

        var matches = sugestoes.Where(s => s.Status == RadarSuggestionStatus.Matched).ToList();

        bool Respondida(Guid? osId) => osId is { } id && ordens.TryGetValue(id, out var os) && os.CustomerRepliedAt is not null;
        bool Agendada(Guid? osId) => osId is { } id && ordens.TryGetValue(id, out var os)
            && os.Status is not (ServiceOrderStatus.Contact or ServiceOrderStatus.Cancelled);
        bool Entregue(Guid? osId) => osId is { } id && ordens.TryGetValue(id, out var os) && os.Status == ServiceOrderStatus.Delivered;
        decimal Receita(Guid? osId) => osId is { } id && ordens.TryGetValue(id, out var os) && os.Status == ServiceOrderStatus.Delivered
            ? os.Total : 0m;

        var geradas = sugestoes.Count;
        var entregues = matches.Count(s => Entregue(s.ServiceOrderId));
        var receita = matches.Sum(s => Receita(s.ServiceOrderId));

        var porUsuario = matches
            .GroupBy(s => s.DecidedById)
            .Select(g => new FunilPorUsuario(
                g.Key,
                g.Key is { } id ? usuarios.GetValueOrDefault(id) ?? "Usuário" : "Sistema",
                g.Count(),
                g.Count(s => Respondida(s.ServiceOrderId)),
                g.Count(s => Entregue(s.ServiceOrderId)),
                g.Sum(s => Receita(s.ServiceOrderId))))
            .OrderByDescending(u => u.Matches)
            .ToList();

        var porSinal = RadarSignalCodes.Todos
            .Select(codigo =>
            {
                var doSinal = sugestoes
                    .Where(s => new RadarSuggestion { SignalsJson = s.SignalsJson }.CodigosDeSinal().Contains(codigo, StringComparer.Ordinal))
                    .ToList();
                var matchesDoSinal = doSinal.Where(s => s.Status == RadarSuggestionStatus.Matched).ToList();
                return new FunilPorSinal(codigo, Rotulos.RadarSinal(codigo), doSinal.Count, matchesDoSinal.Count,
                    matchesDoSinal.Count(s => Entregue(s.ServiceOrderId)),
                    matchesDoSinal.Sum(s => Receita(s.ServiceOrderId)));
            })
            .Where(f => f.Geradas > 0)
            .OrderByDescending(f => f.Matches)
            .ToList();

        static decimal Taxa(int parte, int total) => total == 0 ? 0m : Math.Round(parte * 100m / total, 1);

        return Results.Ok(new MetricasDoRadar(
            de, ate,
            geradas,
            sugestoes.Count(s => s.ShownCount > 0),
            sugestoes.Count(s => s.SkippedByUserIds.Length > 0),
            sugestoes.Count(s => s.Status == RadarSuggestionStatus.Snoozed),
            sugestoes.Count(s => s.Status == RadarSuggestionStatus.NotApplicable),
            sugestoes.Count(s => s.Status == RadarSuggestionStatus.Expired),
            matches.Count,
            matches.Count(s => Respondida(s.ServiceOrderId)),
            matches.Count(s => Agendada(s.ServiceOrderId)),
            entregues,
            receita,
            Taxa(matches.Count, geradas),
            Taxa(matches.Count(s => Respondida(s.ServiceOrderId)), matches.Count),
            Taxa(entregues, matches.Count),
            porUsuario,
            porSinal));
    }

    /// <summary><c>GET /api/radar/regras/alertas</c> — sinais com 3+ "não se aplica" seguidos.</summary>
    private static async Task<IResult> AlertasDeRegra(HttpContext ctx, AppDbContext db, RadarQueueService fila,
        CancellationToken ct)
    {
        if (await RadarAcesso.ExigirAsync(ctx, db, Permissoes.Manutencao.EditarIntervalos, ct) is { } erro) return erro;

        var alertas = await fila.AlertasDeRegraAsync(Usuario.Tenant(ctx), ct);

        return Results.Ok(alertas.Select(a => new AlertaDeRegraResponse(
            a.Sinal,
            Rotulos.RadarSinal(a.Sinal),
            a.Vezes,
            a.UltimaEm,
            a.Motivos,
            a.Motivos.Select(m => Enum.TryParse<NotApplicableReason>(m, out var motivo) ? Rotulos.RadarMotivo(motivo) : m).ToList(),
            a.TipoManutencaoId)).ToList());
    }

    // ───────────────────────── Apoio ─────────────────────────

    private static IResult Responder(RadarDecisao decisao)
    {
        if (decisao.Ok && decisao.Sugestao is not null) return Results.Ok(RadarMapas.Decisao(decisao));

        return decisao.Code switch
        {
            "nao_encontrado" => Erros.NotFound("Sugestão não encontrada."),
            RadarAcesso.CodigoSugestaoInvalida => RadarAcesso.SugestaoInvalida(
                decisao.Motivo switch
                {
                    "ja_decidida" => "Esta sugestão já foi decidida. Atualize o Radar.",
                    "match_nao_desfaz" => "O Match não se desfaz por aqui: cancele a OS criada.",
                    "janela_encerrada" => "O prazo para desfazer passou.",
                    _ => "Esta sugestão não aceita mais esta ação.",
                },
                decisao.Motivo ?? "invalida"),
            _ => Erros.BadRequest("Não foi possível registrar a decisão.", decisao.Code ?? Erros.Codigos.Validacao),
        };
    }

    /// <summary>
    /// Monta os cartões de uma página: carrega veículos, clientes, serviços, o total de OS de cada
    /// cliente e o SELO DE NÍVEL de cada um em CONSULTAS POR LOTE. Uma consulta por cartão deixaria o
    /// deck lento justamente no celular do pátio, que é onde ele mais é usado.
    ///
    /// <para>
    /// O cliente carregado aqui é o de AGORA, e é dele que sai o "enviável" do cartão (ver
    /// <see cref="RadarMapas.Cartao"/>): o consentimento pode ter sido revogado depois de a
    /// sugestão nascer, e o cartão não pode prometer um envio que o <c>NotificationDispatcher</c>
    /// já vai suprimir. A leitura em lote é o que permite isso sem custo por cartão.
    /// </para>
    /// </summary>
    private static async Task<List<CartaoDoRadar>> CartoesAsync(AppDbContext db, ITierReader selos, Guid tenantId,
        IReadOnlyList<RadarSuggestion> sugestoes, Guid? usuarioId, IFileStorage storage, CancellationToken ct)
    {
        if (sugestoes.Count == 0) return [];

        var veiculoIds = sugestoes.Select(s => s.VehicleId).Distinct().ToList();
        var clienteIds = sugestoes.Select(s => s.CustomerId).Distinct().ToList();
        var servicoIds = sugestoes.SelectMany(s => s.SuggestedServiceIds).Distinct().ToList();

        var veiculos = await db.Vehicles.AsNoTracking()
            .Where(v => veiculoIds.Contains(v.Id))
            .ToDictionaryAsync(v => v.Id, ct);

        var clientes = await db.Customers.AsNoTracking()
            .Where(c => clienteIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, ct);

        var servicos = servicoIds.Count == 0
            ? []
            : await db.ServiceCatalogItems.AsNoTracking()
                .Where(s => servicoIds.Contains(s.Id))
                .ToDictionaryAsync(s => s.Id, RadarMapas.Servico, ct);

        var entregues = await db.ServiceOrders.AsNoTracking()
            .Where(o => clienteIds.Contains(o.CustomerId) && o.Status == ServiceOrderStatus.Delivered)
            .GroupBy(o => o.CustomerId)
            .Select(g => new { ClienteId = g.Key, Total = g.Count(), Ultima = g.Max(o => o.DeliveredAt) })
            .ToListAsync(ct);

        var historico = entregues.ToDictionary(e => e.ClienteId, e => e);

        // O selo de nível da fila inteira em UMA consulta (API §25). É o card em que o nível mais
        // vale: a decisão é ligar ou não para este cliente.
        var selosPorCliente = await SelosDeNivel.LoteAsync(selos, tenantId, clienteIds, ct);

        return sugestoes.Select(s =>
        {
            var dados = historico.GetValueOrDefault(s.CustomerId);
            return RadarMapas.Cartao(
                s,
                veiculos.GetValueOrDefault(s.VehicleId),
                clientes.GetValueOrDefault(s.CustomerId),
                servicos,
                usuarioId,
                dados?.Total ?? 0,
                dados?.Ultima is { } u ? DateOnly.FromDateTime(u) : null,
                selosPorCliente.Do(s.CustomerId),
                // VEI-09: no deck isso vale dobrado — quem decide o match reconhece o carro que já
                // passou pela oficina, e não a foto de catálogo do modelo.
                ImagemDoCarro.Url(storage, veiculos.GetValueOrDefault(s.VehicleId)));
        }).ToList();
    }

    /// <summary>
    /// Paginação por CURSOR sobre a ordem do usuário (que é embaralhada e não ordenável em SQL): o
    /// cursor é <c>{posição}:{id}</c> do último cartão entregue. Simples, estável durante o dia e
    /// sem número de página — o deck só anda para a frente.
    ///
    /// <para>
    /// <b>A POSIÇÃO ENTROU EM 15/12/2026, e não é redundância.</b> O cursor era só o id, e quando
    /// ele não era encontrado na lista o início voltava a ZERO: a fila recomeçava do primeiro
    /// cartão, em silêncio, como se o cliente tivesse chegado ao fim e voltado ao começo.
    /// </para>
    ///
    /// <para>
    /// E não era caso raro: a lista é remontada a cada pedido, então basta alguém dar Match ou
    /// pular AQUELE cartão entre uma página e a seguinte para o id sumir. Quem estava rolando o
    /// deck via os mesmos dez cartões de novo e concluía que o sistema travou — foi assim que o
    /// "10 de 37" apareceu repetindo.
    /// </para>
    ///
    /// <para>
    /// O id continua mandando quando é achado: ele é a verdade, porque a ordem pode ter mudado. A
    /// posição é só a rede de proteção para quando ele não existe mais. Cursor antigo (só o id)
    /// continua valendo — e, não achando nada, agora para em vez de recomeçar.
    /// </para>
    /// </summary>
    public static List<RadarSuggestion> Paginar(IReadOnlyList<RadarSuggestion> itens, string? cursor, int limite,
        out string? proximoCursor)
    {
        var inicio = InicioDoCursor(itens, cursor);

        var pagina = itens.Skip(inicio).Take(limite).ToList();
        proximoCursor = inicio + pagina.Count < itens.Count && pagina.Count > 0
            ? $"{inicio + pagina.Count - 1}:{pagina[^1].Id}"
            : null;
        return pagina;
    }

    /// <summary>De onde a página começa. Público para o teste: é a regra toda num lugar só.</summary>
    public static int InicioDoCursor(IReadOnlyList<RadarSuggestion> itens, string? cursor)
    {
        if (string.IsNullOrWhiteSpace(cursor)) return 0;

        var partes = cursor.Split(':', 2);
        var textoDoId = partes.Length == 2 ? partes[1] : partes[0];

        if (Guid.TryParse(textoDoId, out var ultimoId))
        {
            for (var i = 0; i < itens.Count; i++)
                if (itens[i].Id == ultimoId) return i + 1;
        }

        // O id sumiu (decidido entre uma página e outra). A posição salva o lugar; sem ela, o
        // antigo `inicio = 0` jogava a pessoa de volta ao primeiro cartão sem avisar.
        if (partes.Length == 2 && int.TryParse(partes[0], out var posicao) && posicao >= 0)
            return Math.Min(posicao + 1, itens.Count);

        // Cursor velho (só o id) com o id já decidido: parar é melhor que recomeçar. Recomeçar
        // mostra cartão repetido e esconde o resto da fila; parar mostra "acabou", e um F5
        // devolve a fila inteira a partir do topo.
        return itens.Count;
    }

    private static RadarPriority? Prioridade(string? valor) =>
        Enum.TryParse<RadarPriority>(valor, ignoreCase: true, out var p) ? p : null;

    private static string? Sinal(string? valor) =>
        RadarSignalCodes.Existe(valor) ? valor : null;

    /// <summary>Dia local da oficina e o começo dele em UTC (os contadores são "de hoje" no fuso do tenant).</summary>
    private static async Task<(DateOnly Hoje, DateTime InicioDoDiaUtc)> DiaLocalAsync(AppDbContext db, Guid tenantId,
        CancellationToken ct)
    {
        var fuso = await db.Tenants.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => t.Timezone)
            .FirstOrDefaultAsync(ct);

        var local = FusoHorario.AgoraLocal(fuso);
        var hoje = DateOnly.FromDateTime(local);
        var inicio = FusoHorario.ParaUtc(hoje.ToDateTime(TimeOnly.MinValue), fuso);
        return (hoje, inicio);
    }

    /// <summary>
    /// Há canal para falar com o CLIENTE — a pergunta do banner do deck. Falha de provedor NÃO
    /// quebra a fila: o cartão aparece, o banner avisa, e o Match segue deixando a mensagem na fila
    /// de envio.
    ///
    /// <para>
    /// <b>Quem responde é o <see cref="RoteadorDeWhatsApp"/>, e não um <c>IWhatsAppSender</c>.</b>
    /// Existem dois provedores registrados e, por decisão documentada em <c>IntegracoesModule</c>,
    /// quem injeta a interface recebe a ÚLTIMA — a uazapi — porque os chamadores antigos querem
    /// falar de SESSÃO (pareamento, QR code, lista de grupos). O banner não quer isso: ele quer
    /// saber se a mensagem do Match tem por onde sair. Com a pergunta errada, uma plataforma com a
    /// Cloud API da Meta configurada e funcionando mostraria "WhatsApp desconectado" para sempre,
    /// porque a sessão da uazapi não está pareada — o aviso mentiria para a oficina. A regra de
    /// "quem atende o cliente" é do roteador (Meta configurada OU sessão conectada) e não se
    /// reescreve aqui.
    /// </para>
    /// </summary>
    private static async Task<bool> CanalDoClienteAsync(RoteadorDeWhatsApp roteador, Guid tenantId, CancellationToken ct)
    {
        try
        {
            return await roteador.AtendeClienteAsync(tenantId, ct);
        }
        catch (Exception)
        {
            return false;
        }
    }
}
