using MareAuto.API.Common;
using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Niveis;

namespace MareAuto.API.Endpoints.Niveis;

/// <summary>
/// O LADO CLIENTE do módulo <c>niveis</c> (API §25.1 e §25.2): a régua da escada, a marca Cliente+ e
/// a ficha de nível de um cliente. O lado equipe tem o arquivo dele e mapeia
/// <c>/api/niveis/equipe/*</c>, então os dois convivem no mesmo prefixo sem colidir.
///
/// <b>Dois <c>config</c> e não um</b> (API §25): os dois lados ligam e desligam separados
/// (<c>CustomerTiersEnabled</c>, <c>TeamLevelsEnabled</c>) e cada um é de um dono no código. A tela
/// de Configurações › Níveis chama os dois, uma aba cada.
///
/// <b>O selo NÃO se busca por aqui em lista.</b> Card do cliente, cabeçalho da OS, card do Radar e
/// resultado da busca recebem o selo EMBUTIDO no DTO do próprio módulo, resolvido no servidor pela
/// porta <see cref="ITierReader"/>. Uma chamada por linha de lista seria N+1 no celular da recepção —
/// é por isso que não existe <c>GET /api/niveis/clientes?ids=…</c>.
///
/// <b>Módulo desligado responde 409 <c>niveis_desligado</c></b> e não 403 <c>modulo_desligado</c>
/// (API §24 e §25): é o contrato desta seção, e o front trata os dois casos em telas diferentes.
/// A guarda vem ANTES da permissão, pelo mesmo motivo do financeiro: com o módulo desligado, até o
/// Dono precisa ler "ligue em Configurações", e não "você não tem permissão".
/// </summary>
public sealed class NiveisClienteEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/niveis").WithTags("Níveis").RequireAuthorization();

        // Régua (niveis.editar)
        g.MapGet("/cliente/config", Config);
        g.MapPut("/cliente/degraus", SalvarEscada);
        g.MapPut("/cliente/vip", SalvarVip);
        g.MapPost("/cliente/simular", Simular);

        // API §25.1 pede `POST /api/niveis/recalcular`, que roda os DOIS lados. Esta rota é a do lado
        // cliente, e de propósito: dois IEndpointModule mapeando o mesmo caminho dariam rota ambígua
        // em produção, e o lado equipe tem o módulo dele. Quem monta a rota do contrato é o
        // integrador, chamando este serviço e o da equipe (está no relatório).
        g.MapPost("/cliente/recalcular", Recalcular);

        // Cliente (niveis.ver para ler; editar/marcar_vip para escrever)
        g.MapGet("/clientes/{clienteId:guid}", Ficha);
        g.MapPost("/clientes/{clienteId:guid}/degrau", FixarDegrau);
        g.MapDelete("/clientes/{clienteId:guid}/degrau", SoltarDegrau);
        g.MapPost("/clientes/{clienteId:guid}/vip", MarcarVip);
    }

    // ───────────────────────── Régua ─────────────────────────

    /// <summary><c>GET /api/niveis/cliente/config</c> — a escada, a marca e o catálogo de métricas.</summary>
    private static async Task<IResult> Config(
        HttpContext ctx, INiveisClienteService servico, CancellationToken ct)
    {
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var flags = await servico.FlagsAsync(tenantId, ct);
        if (!flags.Ligado) return Desligado();
        if (Permissoes.Exigir(ctx, Permissoes.Niveis.Editar) is { } erro) return erro;

        var degraus = await servico.EscadaAsync(tenantId, rastrear: false, ct);
        var vip = await servico.VipAsync(tenantId, rastrear: false, ct);
        var porDegrau = await servico.ClientesPorDegrauAsync(tenantId, ct);
        var vipQuantos = await servico.ClientesVipAsync(tenantId, ct);
        var calculadoEm = await servico.CalculadoEmAsync(tenantId, ct);

        return Results.Ok(new ConfigDoClienteResponse(
            Ligado: true,
            Degraus: degraus.Select(t => new DegrauDaConfig(
                t.Id,
                t.Name,
                t.Order,
                t.Color,
                // O base é "todo mundo" por definição: devolver uma regra vazia faria a tela
                // desenhar um editor de condição que não decide nada.
                t.EhBase ? null : RegrasDeNivel.Ler(t.RulesJson),
                BeneficiosDeNivel.Ler(t.BenefitsJson),
                t.IsActive,
                porDegrau.GetValueOrDefault(t.Id),
                t.GraceDays,
                t.EhBase)).ToList(),
            Vip: new VipDaConfig(
                vip.Enabled,
                vip.Name,
                vip.Color,
                vip.AutomaticEnabled,
                RegrasDeNivel.Ler(vip.RulesJson),
                BeneficiosDeNivel.Ler(vip.BenefitsJson),
                vip.GraceDays,
                vip.AnnounceToCustomer,
                vipQuantos),
            Metricas: CalculadoraDeMetricas.CatalogoDe(flags.Financeiro, flags.Pesquisa)
                .Select(m => new MetricaDoEditor(m.Campo, m.Rotulo, m.Tipo, m.Unidade)).ToList(),
            CalculadoEm: calculadoEm));
    }

    /// <summary><c>PUT /api/niveis/cliente/degraus</c> — a escada inteira de uma vez.</summary>
    private static async Task<IResult> SalvarEscada(
        EscadaRequest req, HttpContext ctx, INiveisClienteService servico, IUnitOfWork uow, CancellationToken ct)
    {
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();
        if (await DesligadoAsync(servico, tenantId, ct) is { } desligado) return desligado;
        if (Permissoes.Exigir(ctx, Permissoes.Niveis.Editar) is { } erro) return erro;

        var resultado = await servico.SalvarEscadaAsync(
            tenantId,
            new EdicaoDaEscada((req.Degraus ?? []).Select(Mapear).ToList()),
            ct);

        if (!resultado.Ok) return Erro(resultado);

        await uow.CommitAsync(ct);
        return await Config(ctx, servico, ct);
    }

    /// <summary><c>PUT /api/niveis/cliente/vip</c> — a marca Cliente+.</summary>
    private static async Task<IResult> SalvarVip(
        VipRequest req, HttpContext ctx, INiveisClienteService servico, IUnitOfWork uow, CancellationToken ct)
    {
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();
        if (await DesligadoAsync(servico, tenantId, ct) is { } desligado) return desligado;
        if (Permissoes.Exigir(ctx, Permissoes.Niveis.Editar) is { } erro) return erro;

        var resultado = await servico.SalvarVipAsync(tenantId, Mapear(req), ct);
        if (!resultado.Ok) return Erro(resultado);

        await uow.CommitAsync(ct);
        return await Config(ctx, servico, ct);
    }

    /// <summary>
    /// <c>POST /api/niveis/cliente/simular</c> — quantos clientes cairiam em cada degrau e quem muda
    /// de marca, <b>sem salvar</b> (NIVEIS decisão 7).
    ///
    /// A simulação mostra o pouso CRU: não aplica a carência de queda, porque carência é tempo e a
    /// pergunta da tela é "que efeito esta régua tem". Dizer "250 clientes caem para Cliente" e
    /// depois nada acontecer por 60 dias confundiria mais do que ajudaria — a tela explica a carência
    /// ao lado do número.
    /// </summary>
    private static async Task<IResult> Simular(
        SimulacaoRequest req, HttpContext ctx, INiveisClienteService servico, CancellationToken ct)
    {
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();
        if (await DesligadoAsync(servico, tenantId, ct) is { } desligado) return desligado;
        if (Permissoes.Exigir(ctx, Permissoes.Niveis.Editar) is { } erro) return erro;

        var escada = req.Degraus is null ? null : new EdicaoDaEscada(req.Degraus.Select(Mapear).ToList());
        var vip = req.Vip is null ? null : Mapear(req.Vip);

        var s = await servico.SimularAsync(tenantId, escada, vip, ct);

        return Results.Ok(new SimulacaoResponse(
            s.Degraus.Select(d => new DegrauDaSimulacao(
                d.Nome, d.Ordem, d.Clientes,
                d.De.Select(o => new OrigemDaSimulacao(o.Degrau, o.Quantos)).ToList())).ToList(),
            new VipDaSimulacao(s.Vip.Quantos, s.Vip.Ganham, s.Vip.Perdem)));
    }

    /// <summary>
    /// <c>POST /api/niveis/cliente/recalcular</c> — roda o cálculo agora, sem esperar as 02:00.
    /// Idempotente: rodar duas vezes não gera segunda linha de histórico nem segundo aviso.
    /// </summary>
    private static async Task<IResult> Recalcular(
        HttpContext ctx, INiveisClienteService servico, IUnitOfWork uow, CancellationToken ct)
    {
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();
        if (await DesligadoAsync(servico, tenantId, ct) is { } desligado) return desligado;
        if (Permissoes.Exigir(ctx, Permissoes.Niveis.Editar) is { } erro) return erro;

        var agora = DateTime.UtcNow;
        var mudancas = await servico.RecalcularAsync(tenantId, agora, ct);
        await uow.CommitAsync(ct);

        return Results.Ok(new RecalculoResponse(mudancas, agora));
    }

    // ───────────────────────── Cliente ─────────────────────────

    /// <summary><c>GET /api/niveis/clientes/{clienteId}</c> — a ficha com a conta aberta (API §25.2).</summary>
    private static async Task<IResult> Ficha(
        Guid clienteId, HttpContext ctx, INiveisClienteService servico, CancellationToken ct)
    {
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();
        if (await DesligadoAsync(servico, tenantId, ct) is { } desligado) return desligado;
        if (Permissoes.Exigir(ctx, Permissoes.Niveis.Ver) is { } erro) return erro;

        var ficha = await servico.FichaAsync(tenantId, clienteId, ct);
        if (ficha is null) return Erros.NotFound("Cliente não encontrado.");

        return Results.Ok(new NivelDoClienteResponse(
            Degrau: ficha.Degrau is { } d ? new DegrauDoCliente(d.Id, d.Name, d.Color, d.Order) : null,
            Manual: ficha.DegrauManual && ficha.DegrauManualId is { } manualId
                ? new ManualDoCliente(manualId, ficha.ManualAte, ficha.ManualMotivo)
                : null,
            Vip: new VipDoCliente(
                ficha.VipMarcado,
                ficha.VipDesde,
                ficha.VipDecisaoHumana is not null,
                ficha.VipAte,
                ficha.VipMotivo,
                ficha.Vip.Name,
                ficha.Vip.Color),
            Beneficios: ficha.Beneficios.Linhas
                .Select(b => new BeneficioDoCliente(b.Chave, b.Rotulo, b.Valor, b.Fonte)).ToList(),
            Metricas: new MetricasDoClienteResponse(
                ficha.Metricas.ValorGasto12m,
                ficha.Metricas.Servicos12m,
                ficha.Metricas.TempoDeCasaMeses,
                ficha.Metricas.VeiculosAtivos,
                ficha.Metricas.AderenciaPreventiva,
                ficha.Metricas.NpsMedio,
                ficha.Metricas.IndicacoesConvertidas,
                ficha.Metricas.Inadimplente),
            Score: ficha.Score,
            CalculadoEm: ficha.CalculadoEm,
            Historico: ficha.Historico
                .Select(h => new HistoricoDoCliente(h.Tipo, h.De, h.Para, h.Motivo, h.Automatico, h.Por, h.Em))
                .ToList()));
    }

    /// <summary><c>POST /api/niveis/clientes/{clienteId}/degrau</c> — fixa o degrau na mão. Motivo obrigatório.</summary>
    private static async Task<IResult> FixarDegrau(
        Guid clienteId, FixarDegrauRequest req, HttpContext ctx, INiveisClienteService servico,
        IUnitOfWork uow, CancellationToken ct)
    {
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();
        if (await DesligadoAsync(servico, tenantId, ct) is { } desligado) return desligado;
        if (Permissoes.Exigir(ctx, Permissoes.Niveis.Editar) is { } erro) return erro;

        var resultado = await servico.FixarDegrauAsync(
            tenantId, clienteId, req.DegrauId, req.Motivo, req.Ate,
            Usuario.UserId(ctx), Usuario.Nome(ctx), ct);

        if (!resultado.Ok) return Erro(resultado);

        await uow.CommitAsync(ct);
        return await Ficha(clienteId, ctx, servico, ct);
    }

    /// <summary><c>DELETE /api/niveis/clientes/{clienteId}/degrau</c> — devolve o cliente ao cálculo automático.</summary>
    private static async Task<IResult> SoltarDegrau(
        Guid clienteId, HttpContext ctx, INiveisClienteService servico, IUnitOfWork uow, CancellationToken ct)
    {
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();
        if (await DesligadoAsync(servico, tenantId, ct) is { } desligado) return desligado;
        if (Permissoes.Exigir(ctx, Permissoes.Niveis.Editar) is { } erro) return erro;

        var resultado = await servico.SoltarDegrauAsync(tenantId, clienteId, Usuario.UserId(ctx), Usuario.Nome(ctx), ct);
        if (!resultado.Ok) return Erro(resultado);

        await uow.CommitAsync(ct);
        return await Ficha(clienteId, ctx, servico, ct);
    }

    /// <summary>
    /// <c>POST /api/niveis/clientes/{clienteId}/vip</c> — marca ou desmarca Cliente+
    /// (<c>niveis.marcar_vip</c>). Motivo obrigatório, sempre auditado.
    /// </summary>
    private static async Task<IResult> MarcarVip(
        Guid clienteId, MarcarVipRequest req, HttpContext ctx, INiveisClienteService servico,
        IUnitOfWork uow, CancellationToken ct)
    {
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();
        if (await DesligadoAsync(servico, tenantId, ct) is { } desligado) return desligado;
        if (Permissoes.Exigir(ctx, Permissoes.Niveis.MarcarVip) is { } erro) return erro;

        var resultado = await servico.MarcarVipAsync(
            tenantId, clienteId, req.Marcar, req.Motivo, req.Ate,
            Usuario.UserId(ctx), Usuario.Nome(ctx), ct);

        if (!resultado.Ok) return Erro(resultado);

        await uow.CommitAsync(ct);
        return await Ficha(clienteId, ctx, servico, ct);
    }

    // ───────────────────────── Guardas e tradução ─────────────────────────

    /// <summary>
    /// Flag do módulo (<c>TiersEnabled</c> + <c>CustomerTiersEnabled</c>); <c>null</c> quando pode
    /// seguir. Fica num lugar só para as oito rotas nunca discordarem.
    /// </summary>
    private static async Task<IResult?> DesligadoAsync(
        INiveisClienteService servico, Guid tenantId, CancellationToken ct)
    {
        var flags = await servico.FlagsAsync(tenantId, ct);
        return flags.Ligado ? null : Desligado();
    }

    private static IResult Desligado() => Erros.Conflict(
        $"O módulo {CodigosDeNiveis.NomeDoModulo} está desligado. Peça ao dono para ativar em Configurações › Módulos.",
        CodigosDeNiveis.NiveisDesligado);

    /// <summary>Traduz o resultado do serviço para a resposta de API §0/§24.</summary>
    private static IResult Erro(ResultadoDeNiveis r)
    {
        // Validação por campo: o `code` vem do resultado (pode ser `regra_invalida`, API §24) e o
        // mapa `fields` vai junto, que é o que destaca a condição errada no editor.
        if (r.Campos.Count > 0)
            return Erros.BadRequest(r.Erro ?? "Confira os campos destacados.",
                r.Codigo ?? Erros.Codigos.Validacao, r.Campos);

        var codigo = r.Codigo ?? Erros.Codigos.Validacao;
        return r.Status switch
        {
            404 => Erros.NotFound(r.Erro!, codigo),
            409 => Erros.Conflict(r.Erro!, codigo),
            403 => Erros.Forbidden(r.Erro!, codigo),
            _ => Erros.BadRequest(r.Erro!, codigo),
        };
    }

    private static DegrauEditado Mapear(DegrauRequest d) =>
        new(d.Id, d.Nome ?? string.Empty, d.Ordem, d.Cor, d.Regras, d.Beneficios, d.Ativo, d.CarenciaDias);

    private static EdicaoDoVip Mapear(VipRequest v) =>
        new(v.Ligado, v.Nome, v.Cor, v.AutomaticoLigado, v.Regras, v.Beneficios, v.CarenciaDias, v.AvisarCliente);
}
