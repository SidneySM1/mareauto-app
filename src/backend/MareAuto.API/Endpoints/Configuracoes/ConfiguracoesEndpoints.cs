using MareAuto.API.Common;
using MareAuto.API.Endpoints.Execucao;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Execution;
using MareAuto.Infrastructure.Services.Maintenance;
using MareAuto.Infrastructure.Services.Settings;

namespace MareAuto.API.Endpoints.Configuracoes;

/// <summary>
/// <c>/api/configuracoes</c> (API §3) — a tela de Configurações (TELAS §3.29; CFG-01).
///
/// Oito abas, três donos. <b>Oficina, Módulos, Parâmetros, Termos e Chips</b> são desta casa: mexem
/// em <c>Tenant</c> e <c>TenantSettings</c>, que são da fundação, pelo
/// <see cref="ITenantSettingsService"/>. <b>Baias e horários</b> são as entidades do módulo
/// <c>agenda</c> pelo <see cref="IBaiasEHorariosService"/>. <b>Checklists</b> são do módulo
/// <c>execucao</c> e passam inteiros pelo <see cref="IChecklistService"/> — a rota é daqui, a regra
/// é de lá (nome único, pelo menos um item, posição de pneu válida, modelo em uso é ARQUIVADO e não
/// excluído, aviso dos itens já respondidos que saíram do modelo). A aba <b>Manutenção</b> não tem
/// rota aqui: o módulo <c>manutencao</c> já publica <c>/api/manutencao/tipos</c> (API §11) e exporta
/// o painel que a tela renderiza — duplicar aqui seria uma segunda verdade sobre os intervalos.
///
/// <b>Serviço de módulo vizinho é resolvido por <c>IServiceProvider.GetService&lt;T&gt;()</c></b>, e
/// não por injeção direta no parâmetro: o minimal API só reconhece um parâmetro como serviço quando
/// ele ESTÁ registrado (<c>IServiceProviderIsService</c>); não estando, trataria o parâmetro como
/// corpo JSON e a rota quebraria de um jeito difícil de entender. Com <c>GetService</c>, sem o
/// módulo <c>execucao</c> na árvore a tela continua subindo e a aba aparece desabilitada com
/// explicação (<c>disponibilidade</c> no <c>GET</c>), em vez de a página inteira cair.
///
/// Permissões (REQUISITOS §3): leitura do <c>GET</c> liberada a qualquer autenticado (é o
/// <c>useSettings</c> da fundação que a consome para esconder campos), escrita em
/// <c>configuracoes.editar</c> (Dono e Gerente) e a aba Módulos em <c>configuracoes.modulos</c> —
/// <b>só Dono</b>, conferido com <see cref="Permissoes.ExigirTotal"/>.
/// </summary>
public sealed class ConfiguracoesEndpoints : IEndpointModule
{
    /// <summary>
    /// 503 quando o módulo vizinho não está registrado. Mesma ideia do <c>os_nao_disponivel</c> de
    /// API §24: "não dá para fazer agora" é diferente de "você mandou algo inválido", e quem chama
    /// precisa distinguir para desabilitar a aba em vez de mostrar erro de validação.
    /// Não existe em <c>Erros.Codigos</c> — anotado para o integrador.
    /// </summary>
    private const string CodigoExecucaoIndisponivel = "execucao_nao_disponivel";

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/configuracoes")
            .WithTags("Configurações")
            .RequireAuthorization()
            .RequireRateLimiting(LimiteDeRequisicoes.Api);

        g.MapGet("", Obter);

        g.MapPut("/oficina", SalvarOficina);
        g.MapPut("/modulos", SalvarModulos);
        g.MapPut("/parametros", SalvarParametros);
        g.MapPut("/termos", SalvarTermos);
        g.MapPut("/chips-queixa", SalvarChips);

        g.MapGet("/baias", ListarBaias);
        g.MapPost("/baias", CriarBaia);
        g.MapPut("/baias/{id:guid}", AtualizarBaia);
        g.MapDelete("/baias/{id:guid}", RemoverBaia);
        g.MapPost("/baias/restaurar-padrao", RestaurarAgenda);

        g.MapGet("/horarios", ListarHorarios);
        g.MapPut("/horarios", SalvarHorarios);

        g.MapGet("/checklists", ListarChecklists);
        g.MapGet("/checklists/{id:guid}", ObterChecklist);
        g.MapPost("/checklists", CriarChecklist);
        g.MapPut("/checklists/{id:guid}", AtualizarChecklist);
        g.MapDelete("/checklists/{id:guid}", ArquivarChecklist);
        g.MapPost("/checklists/restaurar-padrao", RestaurarChecklists);
    }

    // ───────────────────────── Leitura ─────────────────────────

    /// <summary>
    /// <c>GET /api/configuracoes</c> — tudo em uma chamada. Liberado a qualquer autenticado: é a
    /// fonte do <c>useSettings</c>, que decide quais menus, campos e colunas o front mostra.
    /// </summary>
    private static async Task<IResult> Obter(
        HttpContext ctx, ITenantSettingsService servico, IUnitOfWork uow, IServiceProvider sp, CancellationToken ct)
    {
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var atual = await servico.ObterAsync(tenantId, ct);
        if (atual is null) return Erros.NotFound("Oficina não encontrada.");

        // A linha de parâmetros pode ter nascido agora (tenant provisionado antes dela existir).
        if (atual.Criada) await uow.CommitAsync(ct);

        return Results.Ok(Montar(ctx, servico, atual, sp));
    }

    // ───────────────────────── Abas da fundação ─────────────────────────

    private static Task<IResult> SalvarOficina(
        OficinaParaSalvar req, HttpContext ctx, ITenantSettingsService servico, IActivityLogger log, IUnitOfWork uow,
        IServiceProvider sp, CancellationToken ct) =>
        GravarAsync(ctx, servico, log, uow, sp, ct,
            (tenantId, s) => s.SalvarOficinaAsync(tenantId, req, ct),
            nameof(Tenant), "configuracoes.oficina.atualizada", Permissoes.Configuracoes.Editar);

    /// <summary>
    /// <c>PUT /api/configuracoes/modulos</c> — <b>só Dono</b> (<c>configuracoes.modulos</c>, que na
    /// matriz tem X apenas na coluna O). Desligar módulo não apaga dado: a resposta diz isso em
    /// <c>avisos</c>, e a tela repete.
    /// </summary>
    private static Task<IResult> SalvarModulos(
        ModulosParaSalvar req, HttpContext ctx, ITenantSettingsService servico, IActivityLogger log, IUnitOfWork uow,
        IServiceProvider sp, CancellationToken ct) =>
        GravarAsync(ctx, servico, log, uow, sp, ct,
            (tenantId, s) => s.SalvarModulosAsync(tenantId, req, ct),
            nameof(TenantSettings), "configuracoes.modulos.atualizados", Permissoes.Configuracoes.Modulos,
            exigirTotal: true, destaque: true);

    private static Task<IResult> SalvarParametros(
        ParametrosParaSalvar req, HttpContext ctx, ITenantSettingsService servico, IActivityLogger log, IUnitOfWork uow,
        IServiceProvider sp, CancellationToken ct) =>
        GravarAsync(ctx, servico, log, uow, sp, ct,
            (tenantId, s) => s.SalvarParametrosAsync(tenantId, req, ct),
            nameof(TenantSettings), "configuracoes.parametros.atualizados", Permissoes.Configuracoes.Editar);

    private static Task<IResult> SalvarTermos(
        TermosBody req, HttpContext ctx, ITenantSettingsService servico, IActivityLogger log, IUnitOfWork uow,
        IServiceProvider sp, CancellationToken ct)
    {
        // "Restaurar padrão" usa os MESMOS textos do seed (SeedData.Termo*Padrao): a oficina que
        // apagou o termo recupera o original sem ninguém reescrever um segundo texto aqui.
        var checkIn = req.RestaurarPadrao == true ? SeedData.TermoDeCheckInPadrao : req.TermoCheckIn;
        var entrega = req.RestaurarPadrao == true ? SeedData.TermoDeEntregaPadrao : req.TermoEntrega;

        return GravarAsync(ctx, servico, log, uow, sp, ct,
            (tenantId, s) => s.SalvarTermosAsync(tenantId, checkIn, entrega, ct),
            nameof(TenantSettings), "configuracoes.termos.atualizados", Permissoes.Configuracoes.Editar);
    }

    private static Task<IResult> SalvarChips(
        ChipsBody req, HttpContext ctx, ITenantSettingsService servico, IActivityLogger log, IUnitOfWork uow,
        IServiceProvider sp, CancellationToken ct)
    {
        var chips = req.RestaurarPadrao == true ? SeedData.ChipsDeQueixaPadrao : req.Chips;

        return GravarAsync(ctx, servico, log, uow, sp, ct,
            (tenantId, s) => s.SalvarChipsAsync(tenantId, chips, ct),
            nameof(TenantSettings), "configuracoes.chips_queixa.atualizados", Permissoes.Configuracoes.Editar);
    }

    // ───────────────────────── Baias (entidades do módulo agenda) ─────────────────────────

    /// <summary>
    /// <c>GET /api/configuracoes/baias?ativas=true</c>. Liberado a qualquer autenticado, e não a
    /// <c>configuracoes.editar</c> como a linha de API §3 sugere: é esta rota que o
    /// <c>osApi.baias()</c> do front chama para escolher a baia na OS, e a Recepção (que não edita
    /// Configurações) precisa da lista. Nome de rampa não é dado de cliente. Escrever, sim, só com
    /// <c>configuracoes.editar</c>.
    /// </summary>
    private static async Task<IResult> ListarBaias(HttpContext ctx, IBaiasEHorariosService servico, CancellationToken ct)
    {
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var apenasAtivas = bool.TryParse(ctx.Request.Query["ativas"].FirstOrDefault(), out var b) && b;
        var baias = await servico.ListarBaiasAsync(tenantId, apenasAtivas, ct);
        return Results.Ok(baias.Select(ConfiguracoesMapas.Baia).ToList());
    }

    private static async Task<IResult> CriarBaia(
        BaiaParaSalvar req, HttpContext ctx, IBaiasEHorariosService servico, IActivityLogger log, IUnitOfWork uow,
        CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Configuracoes.Editar) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var r = await servico.CriarBaiaAsync(tenantId, req, ct);
        if (!r.Ok) return Responder(r.Erro!);

        log.Log(nameof(Bay), r.Baia!.Id, "configuracoes.baia.criada", new { r.Baia.Name, tipo = r.Baia.Type.ToString() });
        await uow.CommitAsync(ct);

        return Results.Ok(new BaiaSalvaResponse(ConfiguracoesMapas.Baia(r.Baia), false, r.Avisos ?? []));
    }

    private static async Task<IResult> AtualizarBaia(
        Guid id, BaiaParaSalvar req, HttpContext ctx, IBaiasEHorariosService servico, IActivityLogger log, IUnitOfWork uow,
        CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Configuracoes.Editar) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var r = await servico.AtualizarBaiaAsync(tenantId, id, req, ct);
        if (!r.Ok) return Responder(r.Erro!);

        log.Log(nameof(Bay), id, "configuracoes.baia.atualizada",
            new { r.Baia!.Name, tipo = r.Baia.Type.ToString(), ativa = r.Baia.IsActive, ordem = r.Baia.SortOrder });
        await uow.CommitAsync(ct);

        return Results.Ok(new BaiaSalvaResponse(ConfiguracoesMapas.Baia(r.Baia), false, r.Avisos ?? []));
    }

    private static async Task<IResult> RemoverBaia(
        Guid id, HttpContext ctx, IBaiasEHorariosService servico, IActivityLogger log, IUnitOfWork uow, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Configuracoes.Editar) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var r = await servico.RemoverBaiaAsync(tenantId, id, ct);
        if (!r.Ok) return Responder(r.Erro!);

        // O serviço DESATIVA quando a baia já tem histórico (e aí devolve a baia inativa com aviso);
        // só exclui a que nunca foi usada.
        var desativada = !r.Baia!.IsActive;
        log.Log(nameof(Bay), id, desativada ? "configuracoes.baia.desativada" : "configuracoes.baia.removida",
            new { r.Baia.Name });
        await uow.CommitAsync(ct);

        return Results.Ok(new BaiaSalvaResponse(
            desativada ? ConfiguracoesMapas.Baia(r.Baia) : null, Removida: !desativada, r.Avisos ?? []));
    }

    /// <summary>
    /// <c>POST /api/configuracoes/baias/restaurar-padrao</c> — recria as baias e os dias que faltam a
    /// partir de <c>AgendaSeedDefaults</c> (a MESMA lista do provisionamento). Não sobrescreve nada.
    /// </summary>
    private static async Task<IResult> RestaurarAgenda(
        HttpContext ctx, IBaiasEHorariosService servico, IActivityLogger log, IUnitOfWork uow, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Configuracoes.Editar) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var filialId = Usuario.BranchId(ctx);
        var (baiasCriadas, diasCriados) = await servico.RestaurarPadraoAsync(tenantId, filialId, ct);

        if (baiasCriadas > 0 || diasCriados > 0)
            log.Log(nameof(Bay), tenantId, "configuracoes.agenda.restaurada",
                new { baiasCriadas, diasCriados }, highlight: true);
        await uow.CommitAsync(ct);

        var baias = await servico.ListarBaiasAsync(tenantId, false, ct);
        var horarios = await servico.ListarHorariosAsync(tenantId, filialId, ct);

        return Results.Ok(new RestaurarAgendaResponse(
            baiasCriadas, diasCriados,
            baias.Select(ConfiguracoesMapas.Baia).ToList(),
            horarios.Dias.Select(ConfiguracoesMapas.Horario).ToList()));
    }

    // ───────────────────────── Horários ─────────────────────────

    private static async Task<IResult> ListarHorarios(
        HttpContext ctx, IBaiasEHorariosService servico, IUnitOfWork uow, CancellationToken ct)
    {
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var horarios = await servico.ListarHorariosAsync(tenantId, Usuario.BranchId(ctx), ct);
        // Só comita quando algum dia nasceu agora: um GET não abre transação à toa.
        if (horarios.Criados > 0) await uow.CommitAsync(ct);

        return Results.Ok(horarios.Dias.Select(ConfiguracoesMapas.Horario).ToList());
    }

    private static async Task<IResult> SalvarHorarios(
        HorariosBody req, HttpContext ctx, IBaiasEHorariosService servico, IActivityLogger log, IUnitOfWork uow,
        CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Configuracoes.Editar) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var filialId = Usuario.BranchId(ctx);
        var r = await servico.SalvarHorariosAsync(tenantId, filialId, req.Dias, ct);
        if (!r.Ok) return Responder(r.Erro!);

        if (r.Mudancas.Count > 0)
            log.Log(nameof(WorkingHours), tenantId, "configuracoes.horarios.atualizados", new { mudancas = r.Mudancas });
        await uow.CommitAsync(ct);

        var horarios = await servico.ListarHorariosAsync(tenantId, filialId, ct);
        return Results.Ok(new HorariosSalvosResponse(horarios.Dias.Select(ConfiguracoesMapas.Horario).ToList(), r.Avisos));
    }

    // ───────────────────────── Checklists (módulo execucao) ─────────────────────────

    private static async Task<IResult> ListarChecklists(HttpContext ctx, IServiceProvider sp, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Configuracoes.Editar) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();
        if (Checklists(sp) is not { } servico) return ExecucaoFora();

        var apenasAtivos = bool.TryParse(ctx.Request.Query["ativos"].FirstOrDefault(), out var b) && b;
        var modelos = await servico.ListarTemplatesAsync(tenantId, apenasAtivos, ct);
        return Results.Ok(modelos.Select(ExecucaoMapas.Template).ToList());
    }

    private static async Task<IResult> ObterChecklist(Guid id, HttpContext ctx, IServiceProvider sp, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Configuracoes.Editar) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();
        if (Checklists(sp) is not { } servico) return ExecucaoFora();

        var modelo = await servico.ObterTemplateAsync(tenantId, id, ct);
        return modelo is null
            ? Erros.NotFound("Modelo de checklist não encontrado.")
            : Results.Ok(ExecucaoMapas.Template(modelo));
    }

    private static Task<IResult> CriarChecklist(
        ChecklistTemplateBody req, HttpContext ctx, IServiceProvider sp, CancellationToken ct) =>
        SalvarChecklistAsync(null, req, ctx, sp, ct);

    private static Task<IResult> AtualizarChecklist(
        Guid id, ChecklistTemplateBody req, HttpContext ctx, IServiceProvider sp, CancellationToken ct) =>
        SalvarChecklistAsync(id, req, ctx, sp, ct);

    /// <summary>
    /// Cria ou edita um modelo. <b>A lista de itens enviada é a lista FINAL</b>: item sem <c>id</c> é
    /// criado, com <c>id</c> é atualizado, ausente é removido — regra do <see cref="IChecklistService"/>.
    /// Item já respondido em alguma OS não é apagado; volta em <c>avisos</c> para a tela mostrar.
    /// </summary>
    private static async Task<IResult> SalvarChecklistAsync(
        Guid? id, ChecklistTemplateBody req, HttpContext ctx, IServiceProvider sp, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Configuracoes.Editar) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();
        if (Checklists(sp) is not { } servico) return ExecucaoFora();

        var tipo = ExecucaoMapas.Enum<ChecklistKind>(req.Tipo);
        if (req.Tipo is { Length: > 0 } && tipo is null)
            return Erros.Validacao(new Dictionary<string, string>
            {
                ["tipo"] = $"Tipo de checklist inválido. Use um destes: {ExecucaoMapas.Valores<ChecklistKind>()}.",
            });

        var itens = (req.Itens ?? [])
            .Select((i, indice) => new ItemParaSalvar(
                i.Id,
                i.Rotulo?.Trim() ?? string.Empty,
                string.IsNullOrWhiteSpace(i.Grupo) ? null : i.Grupo.Trim(),
                i.Ordem ?? (indice + 1) * 10,
                i.MaintenanceTypeId,
                i.ServicoSugeridoId,
                string.IsNullOrWhiteSpace(i.PosicaoPneu) ? null : i.PosicaoPneu.Trim().ToUpperInvariant()))
            .ToList();

        var pedido = new TemplateParaSalvar(
            tenantId,
            id,
            req.Nome?.Trim() ?? string.Empty,
            tipo ?? ChecklistKind.Inspection,
            req.Padrao ?? false,
            req.ExigidoNoPronto ?? false,
            req.Ativo ?? true,
            req.Ordem ?? 0,
            itens,
            Usuario.UserId(ctx),
            Usuario.Nome(ctx));

        // O serviço do módulo execucao valida, grava o ActivityLog e comita: nada de segundo commit aqui.
        var r = await servico.SalvarTemplateAsync(pedido, ct);
        if (!r.Ok) return ResponderExecucao(r.Erro!);

        return Results.Ok(new ChecklistTemplateResposta(
            r.Template is null ? null : ExecucaoMapas.Template(r.Template), r.Avisos));
    }

    /// <summary>
    /// <c>DELETE</c> de modelo: o serviço ARQUIVA quando o modelo já foi usado (os resultados nas OS
    /// continuam fazendo sentido) e só exclui o que nunca foi respondido.
    /// </summary>
    private static async Task<IResult> ArquivarChecklist(Guid id, HttpContext ctx, IServiceProvider sp, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Configuracoes.Editar) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();
        if (Checklists(sp) is not { } servico) return ExecucaoFora();

        var r = await servico.ArquivarTemplateAsync(tenantId, id, Usuario.UserId(ctx), Usuario.Nome(ctx), ct);
        if (!r.Ok) return ResponderExecucao(r.Erro!);

        return Results.Ok(new ChecklistTemplateResposta(
            r.Template is null ? null : ExecucaoMapas.Template(r.Template), r.Avisos));
    }

    private static async Task<IResult> RestaurarChecklists(HttpContext ctx, IServiceProvider sp, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Configuracoes.Editar) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();
        if (Checklists(sp) is not { } servico) return ExecucaoFora();

        var criados = await servico.RestaurarPadraoAsync(tenantId, Usuario.UserId(ctx), Usuario.Nome(ctx), ct);
        var modelos = await servico.ListarTemplatesAsync(tenantId, false, ct);

        return Results.Ok(new RestaurarChecklistsResponse(criados, modelos.Select(ExecucaoMapas.Template).ToList()));
    }

    // ───────────────────────── Auxiliares ─────────────────────────

    /// <summary>Serviço de modelos de checklist, se o módulo <c>execucao</c> estiver registrado.</summary>
    private static IChecklistService? Checklists(IServiceProvider sp) => sp.GetService<IChecklistService>();

    /// <summary>
    /// Caminho comum das cinco abas da fundação: permissão → serviço → <c>ActivityLog</c> →
    /// <c>Commit</c> → devolve o estado NOVO inteiro. Devolver tudo (e não só o pedaço salvo) é o que
    /// deixa o front atualizar o cache de <c>["configuracoes", tenantId]</c> com a resposta na mão.
    /// </summary>
    private static async Task<IResult> GravarAsync(
        HttpContext ctx,
        ITenantSettingsService servico,
        IActivityLogger log,
        IUnitOfWork uow,
        IServiceProvider sp,
        CancellationToken ct,
        Func<Guid, ITenantSettingsService, Task<ResultadoDeConfiguracao>> acao,
        string entidade,
        string acaoLog,
        string permissao,
        bool exigirTotal = false,
        bool destaque = false)
    {
        var negado = exigirTotal ? Permissoes.ExigirTotal(ctx, permissao) : Permissoes.Exigir(ctx, permissao);
        if (negado is not null) return negado;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var r = await acao(tenantId, servico);
        if (!r.Ok) return Responder(r.Erro!);

        // Só registra quando algo mudou de fato: "salvar sem mexer em nada" não suja a auditoria.
        if (r.Mudancas.Count > 0)
            log.Log(entidade, tenantId, acaoLog, new { mudancas = r.Mudancas }, highlight: destaque);
        await uow.CommitAsync(ct);

        var atual = await servico.ObterAsync(tenantId, ct);
        if (atual is null) return Erros.NotFound("Oficina não encontrada.");

        return Results.Ok(new SalvoResponse(Montar(ctx, servico, atual, sp), r.Avisos));
    }

    /// <summary>Payload completo do <c>GET</c>, reaproveitado como resposta de toda gravação.</summary>
    private static ConfiguracoesResponse Montar(
        HttpContext ctx, ITenantSettingsService servico, ConfiguracaoDaOficina atual, IServiceProvider sp)
    {
        var disponibilidade = new DisponibilidadeResponse(
            Baias: true,
            Checklists: Checklists(sp) is not null,
            Manutencao: sp.GetService<IMaintenancePlanCalculator>() is not null);

        var permissoes = new PermissoesDaTelaResponse(
            Editar: Permissoes.Pode(ctx, Permissoes.Configuracoes.Editar),
            Modulos: Permissoes.PodeTotal(ctx, Permissoes.Configuracoes.Modulos));

        return ConfiguracoesMapas.Tudo(
            atual.Oficina, atual.Parametros, servico.LerChips(atual.Parametros), disponibilidade, permissoes);
    }

    /// <summary>Traduz o erro de negócio das Configurações na resposta HTTP de API §0.</summary>
    private static IResult Responder(ConfiguracaoErro erro)
    {
        if (erro.NaoEncontrado) return Erros.NotFound(erro.Mensagem, erro.Code);
        if (erro.Conflito)
            return Results.Conflict(new { error = erro.Mensagem, code = erro.Code, itens = erro.Detalhes ?? [] });

        return Erros.BadRequest(erro.Mensagem, erro.Code,
            erro.Campos is { Count: > 0 } c ? c.ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal) : null);
    }

    /// <summary>Traduz o erro de negócio que vem do serviço de checklists (módulo execucao).</summary>
    private static IResult ResponderExecucao(ExecucaoErro erro)
    {
        if (erro.NaoEncontrado) return Erros.NotFound(erro.Mensagem, erro.Code);
        if (erro.SemPermissao) return Erros.Forbidden(erro.Mensagem, erro.Code);
        if (erro.Code == ExecucaoErro.Codigos.ConflitoEdicao) return Erros.ConflitoEdicao();
        return Erros.BadRequest(erro.Mensagem, erro.Code);
    }

    private static IResult ExecucaoFora() =>
        Results.Json(
            new
            {
                error = "A aba de checklists depende do módulo Pátio, que não está no ar nesta instalação.",
                code = CodigoExecucaoIndisponivel,
            },
            statusCode: StatusCodes.Status503ServiceUnavailable);
}
