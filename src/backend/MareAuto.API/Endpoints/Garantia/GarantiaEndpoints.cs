using MareAuto.API.Common;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Warranties;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Garantia;

/// <summary>
/// <c>/api/garantias</c> (API §12; TELAS §3.21) — a garantia por item que a oficina HONRA. Três
/// perguntas respondidas aqui, nesta ordem de uso no balcão:
/// <list type="number">
///   <item>"este serviço ainda está na garantia?" → <see cref="Listar"/> com busca por placa e
///   <see cref="PorVeiculo"/>;</item>
///   <item>"o que esta OS garantiu, e o que mais o carro tem?" → <see cref="PorOs"/>, que alimenta a
///   aba Garantias do detalhe (<c>registerOsTab</c> key <c>garantias</c>);</item>
///   <item>"o cliente voltou com o mesmo problema" → <see cref="Acionar"/>, que registra o retorno e
///   publica <c>warranty.claimed</c>.</item>
/// </list>
///
/// A ABERTURA da OS de retorno continua sendo do módulo <c>os</c>
/// (<c>POST /api/os/{id}/garantia/abrir</c> → wizard de Nova entrada com <c>garantiaOsId</c>, API §7):
/// a OS é o agregado dele. Aqui registra-se o LADO DA GARANTIA desse retorno.
/// </summary>
public sealed class GarantiaEndpoints : IEndpointModule
{
    /// <summary>Teto de veículos casados por busca de placa (o filtro é um <c>IN</c>).</summary>
    private const int TetoDeVeiculosNaBusca = 200;

    /// <summary>Teto de garantias lidas para os contadores das abas (do recorte, não da página).</summary>
    private const int TetoDeContadores = 5000;

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/garantias")
            .WithTags("Garantia")
            .RequireAuthorization();

        g.MapGet("/", Listar);
        g.MapGet("/veiculo/{veiculoId:guid}", PorVeiculo);
        g.MapGet("/os/{osId:guid}", PorOs);
        g.MapPut("/{id:guid}", Editar);
        g.MapPost("/acionar", Acionar);
    }

    // ───────────────────────── Lista (TELAS §3.21) ─────────────────────────

    /// <summary>
    /// <c>GET /api/garantias?status=&amp;placa=&amp;expirandoEmDias=</c> — paginado, com os contadores
    /// das quatro abas calculados sobre o recorte inteiro (não sobre a página): a aba "Expirando (15)"
    /// precisa mostrar o total, senão o número muda ao virar a página.
    /// </summary>
    private static async Task<IResult> Listar(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Garantia.Ver) is { } erro) return erro;

        var pagina = Paginacao.Ler(ctx.Request);
        var filtro = LerFiltro(ctx.Request);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);

        var consulta = db.ServiceWarranties.AsNoTracking().AsQueryable();

        // Busca por placa (ou `q` livre): resolve os veículos primeiro e filtra por id. É uma consulta
        // a mais, mas evita um JOIN que este módulo não pode declarar (Vehicle é de outro dono).
        var busca = filtro.Placa ?? pagina.Q;
        if (!string.IsNullOrWhiteSpace(busca))
        {
            var alvo = (Placa.Normalizar(busca) ?? busca).Trim().ToUpperInvariant();
            var veiculoIds = await db.Vehicles.AsNoTracking()
                .Where(v => v.Plate != null && v.Plate.Contains(alvo))
                .Take(TetoDeVeiculosNaBusca)
                .Select(v => v.Id)
                .ToListAsync(ct);

            // Sem veículo casando, a busca ainda pode ser pelo nome do item garantido. `ToUpper()`
            // dos dois lados porque `LIKE` é sensível a maiúsculas no PostgreSQL (não no SQLite):
            // sem isso, "pastilha" não acharia "Pastilhas de freio" em produção e acharia em teste.
            consulta = veiculoIds.Count > 0
                ? consulta.Where(g => veiculoIds.Contains(g.VehicleId) || g.Description.ToUpper().Contains(alvo))
                : consulta.Where(g => g.Description.ToUpper().Contains(alvo));
        }

        if (filtro.VeiculoId is { } veiculoId) consulta = consulta.Where(g => g.VehicleId == veiculoId);
        if (filtro.ClienteId is { } clienteId) consulta = consulta.Where(g => g.CustomerId == clienteId);
        if (filtro.OsId is { } osId) consulta = consulta.Where(g => g.ServiceOrderId == osId);

        // Contadores das abas: o recorte sem o filtro de situação.
        var doRecorte = await consulta
            .OrderByDescending(g => g.StartsAt)
            .Take(TetoDeContadores)
            .Select(g => new { g.Status, g.EndsAt })
            .ToListAsync(ct);

        var contadores = new ContadoresDeGarantia(
            Vigentes: doRecorte.Count(g => g.Status == WarrantyStatus.Active),
            Expirando: doRecorte.Count(g => g.Status == WarrantyStatus.Active && Expirando(g.EndsAt, hoje, filtro.ExpirandoEmDias)),
            Acionadas: doRecorte.Count(g => g.Status == WarrantyStatus.Claimed),
            Expiradas: doRecorte.Count(g => g.Status == WarrantyStatus.Expired),
            Anuladas: doRecorte.Count(g => g.Status == WarrantyStatus.Void));

        if (filtro.Status.Count > 0)
            consulta = consulta.Where(g => filtro.Status.Contains(g.Status));

        if (filtro.SomenteExpirando)
        {
            var limite = hoje.AddDays(filtro.ExpirandoEmDias);
            consulta = consulta.Where(g => g.Status == WarrantyStatus.Active
                                           && g.EndsAt != null && g.EndsAt >= hoje && g.EndsAt <= limite);
        }

        var total = await consulta.CountAsync(ct);

        // Vigente/expirando: o que vence primeiro no topo. Vencida/acionada/anulada: a mais recente
        // primeiro — é o histórico, e ninguém procura a de 2024 antes da de ontem.
        var vigentesPrimeiro = filtro.SomenteExpirando
                               || (filtro.Status.Count > 0 && filtro.Status.All(s => s == WarrantyStatus.Active));

        var ordenada = vigentesPrimeiro
            ? consulta.OrderBy(g => g.EndsAt).ThenBy(g => g.EndKm)
            : consulta.OrderByDescending(g => g.StartsAt).ThenByDescending(g => g.CreatedAt);

        var garantias = await ordenada.Aplicar(pagina).ToListAsync(ct);
        var contexto = await GarantiaMapas.CarregarAsync(db, garantias, TelefoneCompleto(ctx), ct);

        return Results.Ok(new GarantiasResposta(
            garantias.Select(g => GarantiaMapas.Item(g, contexto)).ToList(),
            total, pagina.Page, pagina.PageSize, contadores));
    }

    // ───────────────────────── Por veículo (API §12) ─────────────────────────

    /// <summary>
    /// <c>GET /api/garantias/veiculo/{veiculoId}</c> — vigentes, expiradas, acionadas e anuladas do
    /// veículo. É o que a ficha do veículo (TELAS §3.17) e o balcão consultam pela placa.
    /// </summary>
    private static async Task<IResult> PorVeiculo(Guid veiculoId, HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Garantia.Ver) is { } erro) return erro;

        var garantias = await db.ServiceWarranties.AsNoTracking()
            .Where(g => g.VehicleId == veiculoId)
            .OrderBy(g => g.EndsAt)
            .ToListAsync(ct);

        var contexto = await GarantiaMapas.CarregarAsync(db, garantias, TelefoneCompleto(ctx), ct);
        var itens = garantias.Select(g => GarantiaMapas.Item(g, contexto)).ToList();

        return Results.Ok(new GarantiasDoVeiculo(
            Vigentes: itens.Where(i => i.Status == WarrantyStatus.Active).ToList(),
            Expiradas: itens.Where(i => i.Status == WarrantyStatus.Expired).OrderByDescending(i => i.Ate).ToList(),
            Acionadas: itens.Where(i => i.Status == WarrantyStatus.Claimed).OrderByDescending(i => i.Inicio).ToList(),
            Anuladas: itens.Where(i => i.Status == WarrantyStatus.Void).OrderByDescending(i => i.Inicio).ToList()));
    }

    // ───────────────────────── Aba Garantias da OS (TELAS §3.6) ─────────────────────────

    /// <summary>
    /// <c>GET /api/garantias/os/{osId}</c> — as garantias que ESTA OS gerou e as outras vigentes do
    /// mesmo veículo (que são as acionáveis). Acréscimo a API §12: a aba Garantias do detalhe precisa
    /// das duas listas e <c>GET /api/os/{id}</c> só devolve as vigentes do veículo.
    /// </summary>
    private static async Task<IResult> PorOs(Guid osId, HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Garantia.Ver) is { } erro) return erro;

        var os = await db.ServiceOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == osId, ct);
        if (os is null) return Erros.NotFound("OS não encontrada.");

        var garantias = await db.ServiceWarranties.AsNoTracking()
            .Where(g => g.ServiceOrderId == osId
                        || (g.VehicleId == os.VehicleId && g.Status == WarrantyStatus.Active))
            .OrderBy(g => g.EndsAt)
            .ToListAsync(ct);

        var contexto = await GarantiaMapas.CarregarAsync(db, garantias, TelefoneCompleto(ctx), ct);
        var itens = garantias.Select(g => (Garantia: g, Item: GarantiaMapas.Item(g, contexto))).ToList();

        int? numeroOriginal = null;
        if (os.WarrantyOfServiceOrderId is { } original)
            numeroOriginal = await db.ServiceOrders.AsNoTracking()
                .Where(o => o.Id == original).Select(o => (int?)o.Number).FirstOrDefaultAsync(ct);

        return Results.Ok(new GarantiasDaOs(
            DaOs: itens.Where(x => x.Garantia.ServiceOrderId == osId).Select(x => x.Item).ToList(),
            DoVeiculo: itens.Where(x => x.Garantia.ServiceOrderId != osId).Select(x => x.Item).ToList(),
            GarantiaDeOsId: os.WarrantyOfServiceOrderId,
            GarantiaDeOsNumero: numeroOriginal,
            Entregue: os.Status == ServiceOrderStatus.Delivered));
    }

    // ───────────────────────── Editar / anular (API §12) ─────────────────────────

    /// <summary>
    /// <c>PUT /api/garantias/{id}</c> — prazo, km e termos, ou a anulação com motivo obrigatório
    /// (<c>garantia.editar</c>, Dono e Gerente). Grava ActivityLog com destaque nos dois casos.
    /// </summary>
    private static async Task<IResult> Editar(Guid id, EditarGarantiaRequest req, HttpContext ctx, AppDbContext db,
        IWarrantyService servico, IUnitOfWork uow, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Garantia.Editar) is { } erro) return erro;

        WarrantyStatus? status = null;
        if (!string.IsNullOrWhiteSpace(req.Status))
        {
            if (!Enum.TryParse<WarrantyStatus>(req.Status, ignoreCase: true, out var parseado))
                return Erros.BadRequest("Situação desconhecida. Para anular, envie status \"Void\" com o motivo.");
            status = parseado;
        }

        var (garantia, falha) = await servico.AtualizarAsync(new PedidoDeEdicaoDeGarantia(
            TenantId: Usuario.Tenant(ctx),
            GarantiaId: id,
            AteData: req.AteData,
            AteKm: req.AteKm,
            Termos: req.Termos,
            Status: status,
            Motivo: req.Motivo,
            LimparAteData: req.LimparAteData,
            LimparAteKm: req.LimparAteKm,
            RowVersion: req.RowVersion,
            AtorId: Usuario.UserId(ctx),
            AtorNome: Usuario.Nome(ctx)), ct);

        if (falha is not null) return Falha(falha);

        await uow.CommitAsync(ct);

        var contexto = await GarantiaMapas.CarregarAsync(db, [garantia!], TelefoneCompleto(ctx), ct);
        return Results.Ok(GarantiaMapas.Item(garantia!, contexto, servico.RowVersion(garantia!)));
    }

    // ───────────────────────── Acionamento (RN-28) ─────────────────────────

    /// <summary>
    /// <c>POST /api/garantias/acionar</c> — liga as garantias da OS original à OS de retorno já criada
    /// e publica <c>warranty.claimed</c> (Gerente, Dono e o mecânico da OS original). Acréscimo a
    /// API §12, porque o <c>/api/os/{id}/garantia/abrir</c> só devolve a URL do wizard: quem fecha o
    /// ciclo depois que a OS nasce é esta rota. É IDEMPOTENTE — chamar de novo com o mesmo retorno não
    /// republica o aviso —, e o <c>WarrantyGenerationJob</c> faz o mesmo sozinho se a tela não chamar.
    /// </summary>
    private static async Task<IResult> Acionar(AcionarGarantiaRequest req, HttpContext ctx, AppDbContext db,
        IWarrantyService servico, IUnitOfWork uow, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Garantia.Acionar) is { } erro) return erro;

        if (req.OsDeRetornoId == Guid.Empty)
            return Erros.BadRequest("Informe a OS de retorno em garantia.");

        var (garantias, falha) = await servico.RegistrarRetornoAsync(
            Usuario.Tenant(ctx), req.OsDeRetornoId, req.GarantiaIds,
            Usuario.UserId(ctx), Usuario.Nome(ctx), ct);

        if (falha is not null) return Falha(falha);

        await uow.CommitAsync(ct);

        var retorno = await db.ServiceOrders.AsNoTracking()
            .Where(o => o.Id == req.OsDeRetornoId).Select(o => (int?)o.Number).FirstOrDefaultAsync(ct);

        var contexto = await GarantiaMapas.CarregarAsync(db, garantias, TelefoneCompleto(ctx), ct);
        return Results.Ok(new AcionamentoRegistrado(
            garantias.Select(g => GarantiaMapas.Item(g, contexto)).ToList(),
            req.OsDeRetornoId,
            retorno ?? 0));
    }

    // ───────────────────────── Apoio ─────────────────────────

    private sealed record Filtro(
        IReadOnlyCollection<WarrantyStatus> Status,
        string? Placa,
        bool SomenteExpirando,
        int ExpirandoEmDias,
        Guid? VeiculoId,
        Guid? ClienteId,
        Guid? OsId);

    /// <summary>
    /// <c>status</c> aceita uma ou várias situações separadas por vírgula (<c>Active,Expired</c>);
    /// <c>expirandoEmDias</c> presente liga a aba Expirando (padrão 15 — NOTIFICACOES §3).
    /// </summary>
    private static Filtro LerFiltro(HttpRequest req)
    {
        var q = req.Query;

        var status = (q["status"].FirstOrDefault() ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => Enum.TryParse<WarrantyStatus>(s, ignoreCase: true, out var valor) ? valor : (WarrantyStatus?)null)
            .Where(s => s is not null)
            .Select(s => s!.Value)
            .Distinct()
            .ToList();

        var temExpirando = q.ContainsKey("expirandoEmDias");
        var dias = int.TryParse(q["expirandoEmDias"], out var d) && d >= 0 ? d : WarrantyService.JanelaDeAvisoEmDias;

        var placa = q["placa"].FirstOrDefault()?.Trim();

        return new Filtro(
            status,
            string.IsNullOrWhiteSpace(placa) ? null : placa,
            temExpirando,
            Math.Min(dias, 365),
            Guid.TryParse(q["veiculoId"], out var v) ? v : null,
            Guid.TryParse(q["clienteId"], out var c) ? c : null,
            Guid.TryParse(q["osId"], out var o) ? o : null);
    }

    private static bool Expirando(DateOnly? ate, DateOnly hoje, int dias) =>
        ate is { } fim && fim >= hoje && fim.DayNumber - hoje.DayNumber <= dias;

    /// <summary>Telefone completo só para quem tem a chave (a flag do mecânico já entra no <c>Pode</c>).</summary>
    private static bool TelefoneCompleto(HttpContext ctx) =>
        Permissoes.Pode(ctx, Permissoes.Clientes.TelefoneCompleto);

    /// <summary><see cref="GarantiaErro"/> → resposta de API §0/§24 com o status HTTP certo.</summary>
    private static IResult Falha(GarantiaErro erro) => erro.Code switch
    {
        CodigosDeGarantia.NaoEncontrado => Erros.NotFound(erro.Mensagem),
        CodigosDeGarantia.ConflitoEdicao => Erros.Conflict(erro.Mensagem, Erros.Codigos.ConflitoEdicao),
        CodigosDeGarantia.OperacaoInvalida => Erros.Conflict(erro.Mensagem, Erros.Codigos.OperacaoInvalida),
        _ => Erros.BadRequest(erro.Mensagem, erro.Code),
    };
}
