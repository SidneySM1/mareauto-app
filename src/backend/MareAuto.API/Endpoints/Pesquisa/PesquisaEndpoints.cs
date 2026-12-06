using MareAuto.API.Common;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Survey;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Pesquisa;

/// <summary>
/// <c>/api/pesquisas</c> (API §19; TELAS §3.23) — a tela de Satisfação: respostas do período com
/// média, NPS e destaque das notas baixas, mais o registro do retorno. Tudo protegido por
/// <c>pesquisa.ver</c> e pela flag <c>SurveyEnabled</c> (<c>403 modulo_desligado</c>).
///
/// O número e o veículo da OS vêm de <see cref="IPesquisaOsPort"/> (a <c>ServiceOrder</c> é do módulo
/// <c>os</c>): sem aquele módulo integrado a lista continua funcionando, só sem o número da OS.
/// </summary>
public sealed class PesquisaEndpoints : IEndpointModule
{
    /// <summary>
    /// Teto de linhas lidas para o resumo. Média, NPS e NPS por mecânico são do PERÍODO inteiro, não
    /// da página, então a consulta traz o recorte todo e pagina em memória. Uma oficina faz dezenas de
    /// pesquisas por mês; o teto só existe para um período absurdo não virar uma consulta gigante.
    /// </summary>
    private const int TetoDoPeriodo = 5000;

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/pesquisas")
            .WithTags("Pesquisa")
            .RequireAuthorization();

        g.MapGet("/", Listar);
        g.MapPost("/{id:guid}/retorno", RegistrarRetorno);
    }

    private static async Task<IResult> Listar(HttpContext ctx, AppDbContext db, ISurveyService servico, IPesquisaOsPort osPort,
        CancellationToken ct)
    {
        if (await PesquisaAcesso.ExigirAsync(ctx, db, ct) is { } erro) return erro;

        var pagina = Paginacao.Ler(ctx.Request);
        var filtro = LerFiltro(ctx.Request);

        var consulta = db.SatisfactionSurveys.AsNoTracking().AsQueryable();

        // Período pela data que o usuário tem em mente: a da resposta e, sem resposta, a do convite.
        if (filtro.De is { } de) consulta = consulta.Where(s => (s.AnsweredAt ?? s.SentAt) >= de);
        if (filtro.Ate is { } ate) consulta = consulta.Where(s => (s.AnsweredAt ?? s.SentAt) < ate);
        if (filtro.MecanicoId is { } mecanicoId) consulta = consulta.Where(s => s.MechanicId == mecanicoId);
        if (filtro.NotaMax is { } notaMax) consulta = consulta.Where(s => s.Score != null && s.Score <= notaMax);

        var pesquisas = await consulta
            .OrderByDescending(s => s.AnsweredAt ?? s.SentAt)
            .ThenByDescending(s => s.CreatedAt)
            .Take(TetoDoPeriodo)
            .ToListAsync(ct);

        var resumo = servico.Resumir(pesquisas);
        var mecanicos = await MecanicosAsync(db, pesquisas, ct);
        var daPagina = pesquisas.Skip(pagina.Skip).Take(pagina.PageSize).ToList();

        var itens = await MontarItensAsync(ctx, db, osPort, daPagina, ct);

        return Results.Ok(new PesquisasResposta(
            itens,
            pesquisas.Count,
            pagina.Page,
            pagina.PageSize,
            new ResumoDasPesquisas(resumo.Respostas, resumo.Enviadas, resumo.TaxaDeResposta, resumo.Media, resumo.Nps,
                resumo.Promotores, resumo.Neutros, resumo.Detratores, resumo.RetornosPendentes),
            mecanicos));
    }

    private static async Task<IResult> RegistrarRetorno(Guid id, RegistrarRetornoRequest req, HttpContext ctx, AppDbContext db,
        ISurveyService servico, CancellationToken ct)
    {
        if (await PesquisaAcesso.ExigirAsync(ctx, db, ct) is { } erro) return erro;

        var pesquisa = await db.SatisfactionSurveys.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (pesquisa is null)
            return Erros.NotFound("Pesquisa não encontrada.");

        if (!pesquisa.Respondida)
            return Erros.BadRequest("Esta pesquisa ainda não foi respondida pelo cliente, então não há retorno a registrar.");

        var texto = req.Texto;
        if (string.IsNullOrWhiteSpace(texto) && req.FeitoPor is null)
            return Erros.Validacao(new Dictionary<string, string>
            {
                ["nota"] = "Escreva o que foi combinado com o cliente ou informe quem fez o retorno.",
            });

        // Quem fez o retorno: o informado no corpo ou, por padrão, quem está clicando.
        var feitoPor = req.FeitoPor ?? Usuario.UserId(ctx);
        await servico.RegistrarRetornoAsync(pesquisa, texto, feitoPor, ct);

        return Results.Ok(new RetornoRegistrado(pesquisa.Id, pesquisa.RetornoFeito, pesquisa.FollowUpNotes, pesquisa.FollowUpDoneById));
    }

    // ───────────────────────── Apoio ─────────────────────────

    private sealed record Filtro(DateTime? De, DateTime? Ate, Guid? MecanicoId, short? NotaMax);

    /// <summary>
    /// <c>de</c> e <c>ate</c> são datas (<c>2026-12-01</c>) e inclusivas para quem lê: <c>ate</c> vira
    /// o início do dia seguinte, senão o último dia do período ficaria de fora.
    /// </summary>
    private static Filtro LerFiltro(HttpRequest req)
    {
        var q = req.Query;
        DateTime? de = DateOnly.TryParse(q["de"], out var d) ? d.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) : null;
        DateTime? ate = DateOnly.TryParse(q["ate"], out var a) ? a.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) : null;
        Guid? mecanico = Guid.TryParse(q["mecanicoId"], out var m) ? m : null;
        short? notaMax = short.TryParse(q["notaMax"], out var n) && NpsCategorias.NotaValida(n) ? n : null;
        return new Filtro(de, ate, mecanico, notaMax);
    }

    /// <summary>
    /// Junta cliente (EF), mecânico (EF) e OS (porta do módulo <c>os</c>) numa só rodada de consultas.
    /// </summary>
    private static async Task<List<PesquisaItem>> MontarItensAsync(HttpContext ctx, AppDbContext db, IPesquisaOsPort osPort,
        List<SatisfactionSurvey> pesquisas, CancellationToken ct)
    {
        if (pesquisas.Count == 0) return [];

        var telefoneCompleto = Permissoes.Pode(ctx, Permissoes.Clientes.TelefoneCompleto);

        var clienteIds = pesquisas.Select(p => p.CustomerId).Distinct().ToList();
        var clientes = await db.Customers.AsNoTracking()
            .Where(c => clienteIds.Contains(c.Id))
            .Select(c => new { c.Id, c.Name, c.Phone })
            .ToDictionaryAsync(c => c.Id, ct);

        var usuarioIds = pesquisas.SelectMany(p => new[] { p.MechanicId, p.FollowUpDoneById })
            .Where(id => id is not null).Select(id => id!.Value).Distinct().ToList();
        var usuarios = usuarioIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.AppUsers.AsNoTracking()
                .Where(u => usuarioIds.Contains(u.Id))
                .Select(u => new { u.Id, u.Name })
                .ToDictionaryAsync(u => u.Id, u => u.Name, ct);

        var osIds = pesquisas.Select(p => p.ServiceOrderId).Distinct().ToList();
        var ordens = await osPort.ResumosAsync(pesquisas[0].TenantId, osIds, ct);

        return pesquisas.Select(p =>
        {
            var cliente = clientes.GetValueOrDefault(p.CustomerId);
            var nome = cliente?.Name ?? "Cliente";
            var os = ordens.GetValueOrDefault(p.ServiceOrderId);
            var categoria = p.Categoria;

            return new PesquisaItem(
                Id: p.Id,
                OsId: p.ServiceOrderId,
                OsNumero: os?.Numero ?? 0,
                Nota: p.Score,
                Categoria: categoria?.ToString(),
                CategoriaRotulo: categoria is { } c ? Rotulos.CategoriaNps(c) : null,
                Comentario: p.Comment,
                EnviadaEm: p.SentAt,
                RespondidaEm: p.AnsweredAt,
                Cliente: new ClienteDaPesquisa(
                    p.CustomerId,
                    nome,
                    PrimeiroNome(nome),
                    telefoneCompleto ? cliente?.Phone : null,
                    Telefone.Mascarar(cliente?.Phone)),
                Veiculo: os?.Veiculo ?? "Veículo",
                Placa: os?.Placa,
                Mecanico: p.MechanicId is { } mec && usuarios.TryGetValue(mec, out var nomeMec)
                    ? new MecanicoDaPesquisa(mec, nomeMec)
                    : null,
                RetornoNecessario: p.RetornoPendente,
                RetornoFeito: p.RetornoFeito,
                RetornoNotas: p.FollowUpNotes,
                RetornoFeitoPorId: p.FollowUpDoneById,
                RetornoFeitoPorNome: p.FollowUpDoneById is { } autor ? usuarios.GetValueOrDefault(autor) : null);
        }).ToList();
    }

    /// <summary>NPS por mecânico do período (TELAS §3.23) — e as opções do filtro de mecânico.</summary>
    private static async Task<List<MecanicoComNps>> MecanicosAsync(AppDbContext db, List<SatisfactionSurvey> pesquisas, CancellationToken ct)
    {
        var ids = pesquisas.Where(p => p.MechanicId is not null).Select(p => p.MechanicId!.Value).Distinct().ToList();
        if (ids.Count == 0) return [];

        var nomes = await db.AppUsers.AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.Name })
            .ToDictionaryAsync(u => u.Id, u => u.Name, ct);

        return pesquisas
            .Where(p => p.MechanicId is not null && p.Score is not null)
            .GroupBy(p => p.MechanicId!.Value)
            .Select(g =>
            {
                var notas = g.Select(p => p.Score!.Value).ToList();
                var promotores = notas.Count(n => NpsCategorias.De(n) == NpsCategory.Promoter);
                var detratores = notas.Count(n => NpsCategorias.De(n) == NpsCategory.Detractor);
                return new MecanicoComNps(
                    g.Key,
                    nomes.GetValueOrDefault(g.Key) ?? "Mecânico",
                    notas.Count,
                    Math.Round(notas.Sum(n => (decimal)n) / notas.Count, 1),
                    NpsCategorias.Calcular(promotores, notas.Count - promotores - detratores, detratores));
            })
            .OrderByDescending(m => m.Respostas)
            .ToList();
    }

    private static string PrimeiroNome(string nome) =>
        nome.Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: > 0 } partes ? partes[0] : nome;
}
