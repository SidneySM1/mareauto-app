using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Services.Ai;

namespace MareAuto.API.Endpoints.Ia;

/// <summary>
/// <c>/api/ia</c> — os três usos de IA que acontecem dentro de uma OS: IA-01 (queixa →
/// diagnóstico, IA.md §4), IA-02 (sugestão de itens de orçamento, §5) e IA-03 (redigir mensagem ao
/// cliente, §6).
///
/// Três coisas valem para TODAS as rotas daqui, e são o motivo de elas existirem num grupo próprio:
/// <list type="number">
///   <item><b>Nenhuma grava nada.</b> As três devolvem texto/estrutura para uma pessoa revisar.
///   Salvar o diagnóstico é do módulo <c>os</c>, inserir item é do <c>orcamento</c> e enviar
///   mensagem é do <c>os</c>/<c>mensagens</c> — cada um com a sua permissão e o seu ActivityLog.
///   Uma IA que escreve direto no banco é uma IA que assina laudo, aprova orçamento e fala com o
///   cliente sem ninguém ter visto.</item>
///   <item><b>Nenhuma devolve erro quando a IA falha.</b> IA desligada, sem chave, sem crédito, fora
///   do ar ou respondendo fora do formato → <c>200</c> com <c>fallback:true</c> e <c>motivo</c> em
///   português. A tela segue funcionando sem a sugestão (IA.md §0). Erro só para o que é erro de
///   verdade: 403 sem permissão, 404 OS inexistente, 429 no limite de chamadas.</item>
///   <item><b>Limite de chamadas <c>ia</c></b> (30/min por tenant, IA.md §0) nas três, porque as três
///   gastam crédito de um provedor externo.</item>
/// </list>
/// </summary>
public sealed class IaEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/ia")
            .WithTags("IA")
            .RequireAuthorization();

        g.MapGet("/estado", Estado);
        g.MapPost("/os/{osId:guid}/diagnostico", Diagnostico).RequireRateLimiting(LimiteDeRequisicoes.Ia);
        g.MapPost("/os/{osId:guid}/itens-de-orcamento", ItensDeOrcamento).RequireRateLimiting(LimiteDeRequisicoes.Ia);
        g.MapPost("/os/{osId:guid}/mensagem", Mensagem).RequireRateLimiting(LimiteDeRequisicoes.Ia);
    }

    // ───────────────────────── Estado ─────────────────────────

    /// <summary>
    /// <c>GET /api/ia/estado</c> — a tela pergunta antes de oferecer o botão. Qualquer pessoa que
    /// enxerga uma OS pode ler: é só o estado da integração, sem segredo nenhum.
    /// </summary>
    private static async Task<IResult> Estado(HttpContext ctx, IaDisponibilidade disponibilidade, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Ver) is { } erro) return erro;

        var estado = await disponibilidade.ObterAsync(Usuario.Tenant(ctx), ct);
        return Results.Ok(new EstadoDaIa(estado.Configurada, estado.Diagnostico, estado.Orcamento,
            estado.Mensagens, estado.Modelo, estado.Motivo));
    }

    // ───────────────────────── IA-01 ─────────────────────────

    /// <summary>
    /// <c>POST /api/ia/os/{osId}/diagnostico</c> — IA-01 (IA.md §4). Exige <c>os.diagnosticar</c>.
    ///
    /// O resultado é SUGESTÃO: volta para a tela, o mecânico edita e salva pelo
    /// <c>POST /api/os/{id}/diagnostico</c> do módulo <c>os</c>. <c>urgencia=nao_dirigir</c> vem com
    /// <c>prioridadeSugerida=Urgent</c> — sugerida, não aplicada.
    /// </summary>
    private static async Task<IResult> Diagnostico(Guid osId, DiagnosticoIaRequest? corpo, HttpContext ctx,
        IaContextoLoader contexto, IaDiagnosticoService servico, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Os.Diagnosticar) is { } erro) return erro;

        var dados = await ContextoAsync(contexto, ctx, osId, ct);
        if (dados.Erro is { } falha) return falha;

        var queixa = string.IsNullOrWhiteSpace(corpo?.Texto)
            ? dados.Contexto!.Os.CustomerComplaint
            : corpo!.Texto!;

        var r = await servico.EstruturarAsync(dados.Contexto!, queixa, ct);

        return Results.Ok(new DiagnosticoIaResponse(
            r.Sintomas,
            r.SistemasProvaveis,
            r.Hipoteses.Select(h => new HipoteseDaIa(h.Descricao, h.Probabilidade)).ToList(),
            r.VerificacoesRecomendadas,
            r.Urgencia,
            r.PerguntasAoCliente,
            r.PrioridadeSugerida,
            r.Fallback,
            r.Motivo));
    }

    // ───────────────────────── IA-02 ─────────────────────────

    /// <summary>
    /// <c>POST /api/ia/os/{osId}/itens-de-orcamento</c> — IA-02 (IA.md §5). Exige
    /// <c>orcamento.editar</c>.
    ///
    /// Devolve linhas para a pessoa MARCAR; a inserção é o <c>POST /api/os/{id}/orcamento/itens</c>
    /// com <c>origem=Ai</c>. <c>catalogoId</c> sempre existe no catálogo do tenant (id inventado é
    /// descartado no servidor) e <c>precoUnitario</c> vem do catálogo — a IA não dá preço.
    /// </summary>
    private static async Task<IResult> ItensDeOrcamento(Guid osId, HttpContext ctx,
        IaContextoLoader contexto, IaOrcamentoService servico, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Orcamento.Editar) is { } erro) return erro;

        var dados = await ContextoAsync(contexto, ctx, osId, ct);
        if (dados.Erro is { } falha) return falha;

        var r = await servico.SugerirAsync(dados.Contexto!, ct);

        return Results.Ok(new SugestaoDeItensResponse(
            r.Itens.Select(i => new ItemSugeridoPelaIa(i.Tipo, i.Descricao, i.CatalogoId, i.Codigo,
                i.Quantidade, i.PrecoUnitario, i.Minutos, i.Urgencia, Rotulos.Urgencia(i.Urgencia),
                i.Justificativa)).ToList(),
            r.Observacoes,
            r.Fallback,
            r.Motivo));
    }

    // ───────────────────────── IA-03 ─────────────────────────

    /// <summary>
    /// <c>POST /api/ia/os/{osId}/mensagem</c> — IA-03 (IA.md §6). Exige
    /// <c>mensagens.enviar_avulsa</c> (quem não pode enviar mensagem não precisa de rascunho de
    /// mensagem).
    ///
    /// Devolve TEXTO para a prévia editável. O envio continua sendo
    /// <c>POST /api/os/{id}/mensagem</c>: nada sai sem clique.
    /// </summary>
    private static async Task<IResult> Mensagem(Guid osId, MensagemIaRequest? corpo, HttpContext ctx,
        IaContextoLoader contexto, IaMensagemService servico, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Mensagens.EnviarAvulsa) is { } erro) return erro;

        var dados = await ContextoAsync(contexto, ctx, osId, ct);
        if (dados.Erro is { } falha) return falha;

        var r = await servico.RedigirAsync(dados.Contexto!, corpo?.Objetivo ?? "livre", corpo?.Instrucao, ct);

        return Results.Ok(new MensagemIaResponse(r.Mensagem, r.Tom, r.Fallback, r.Motivo,
            IaMensagemService.TamanhoMaximo));
    }

    // ───────────────────────── Apoio ─────────────────────────

    /// <summary>Contexto da OS carregado, ou o 404/403 pronto.</summary>
    private readonly record struct Carregado(IaContextoDaOs? Contexto, IResult? Erro);

    private static async Task<Carregado> ContextoAsync(IaContextoLoader contexto, HttpContext ctx, Guid osId,
        CancellationToken ct)
    {
        var dados = await contexto.DaOsAsync(Usuario.Tenant(ctx), osId, ct);
        if (dados is null) return new Carregado(null, Erros.NotFound("OS não encontrada."));
        if (!PodeVerEstaOs(dados.Os, ctx)) return new Carregado(null, Erros.Forbidden());
        return new Carregado(dados, null);
    }

    /// <summary>
    /// Mecânico tem <c>os.ver</c> no modo "próprio" (REQUISITOS §3): só a OS atribuída a ele. Mesma
    /// regra dos módulos <c>os</c> e <c>orcamento</c> — a IA não pode ser a porta lateral que mostra
    /// a queixa e o histórico de um carro que não é do mecânico.
    /// </summary>
    private static bool PodeVerEstaOs(ServiceOrder os, HttpContext ctx)
    {
        var papel = Usuario.Papel(ctx);
        if (papel is null) return false;
        if (Permissoes.ModoDe(papel.Value, Permissoes.Os.Ver) != Permissoes.Modo.Proprio) return true;

        var usuarioId = Usuario.UserId(ctx);
        return usuarioId is not null && (os.LeadMechanicId == usuarioId || os.AssignedAgentId == usuarioId);
    }
}
