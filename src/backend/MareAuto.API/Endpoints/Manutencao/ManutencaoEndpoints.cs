using MareAuto.API.Common;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Maintenance;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Manutencao;

/// <summary>
/// Rotas do plano de manutenção preventiva (API §11). É a fonte dos sinais do Radar: o plano por
/// veículo (<c>MaintenancePlan</c>) diz o que está vencido, o que vence em breve e o que a oficina
/// nunca registrou. Toda mutação grava <c>ActivityLog</c> e recalcula o plano (RN-30).
/// </summary>
public sealed class ManutencaoEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/manutencao").WithTags("Manutenção").RequireAuthorization();

        g.MapGet("/tipos", ListarTipos);
        g.MapPut("/tipos/{id:guid}", AtualizarTipo);
        g.MapPost("/tipos/restaurar-padrao", RestaurarPadrao);

        g.MapGet("/veiculos/{veiculoId:guid}/plano", VerPlano);
        g.MapPut("/veiculos/{veiculoId:guid}/plano/{tipoId:guid}", AjustarPlano);
        g.MapGet("/veiculos/{veiculoId:guid}/historico", VerHistorico);
        g.MapPost("/veiculos/{veiculoId:guid}/registros", CriarRegistro);
        g.MapPost("/veiculos/{veiculoId:guid}/recalcular", Recalcular);

        g.MapGet("/vencendo", ListarVencendo);
    }

    // ───────────────────────── Tipos ─────────────────────────

    /// <summary><c>GET /api/manutencao/tipos?ativo=</c> — os 23 tipos semeados e os que a oficina criou.</summary>
    private static async Task<IResult> ListarTipos(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Manutencao.Ver) is { } erro) return erro;

        var ativo = ctx.Request.Query["ativo"].FirstOrDefault();
        var query = db.MaintenanceTypes.AsNoTracking().AsQueryable();
        if (bool.TryParse(ativo, out var somente)) query = query.Where(t => t.IsActive == somente);

        var tipos = await query.OrderBy(t => t.SortOrder).ThenBy(t => t.Name).ToListAsync(ct);
        return Results.Ok(tipos.Select(Mapear).ToList());
    }

    /// <summary><c>PUT /api/manutencao/tipos/{id}</c> — intervalo padrão da oficina, nome e ativo (MAN-01).</summary>
    private static async Task<IResult> AtualizarTipo(
        Guid id, AtualizarTipoRequest req, HttpContext ctx, AppDbContext db, IUnitOfWork uow, IActivityLogger log, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Manutencao.EditarIntervalos) is { } erro) return erro;

        var tipo = await db.MaintenanceTypes.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (tipo is null) return Erros.NotFound("Tipo de manutenção não encontrado.");

        if (ValidarIntervalos(req.IntervaloKm, req.IntervaloMeses) is { } invalido) return invalido;

        var nome = req.Nome?.Trim();
        if (nome is not null && (nome.Length < 2 || nome.Length > 120))
            return Erros.Validacao(new Dictionary<string, string> { ["nome"] = "O nome deve ter entre 2 e 120 caracteres." });

        var antes = new { tipo.Name, tipo.DefaultIntervalKm, tipo.DefaultIntervalMonths, tipo.IsActive };

        if (nome is not null) tipo.Name = nome;
        if (req.IntervaloKm is not null) tipo.DefaultIntervalKm = req.IntervaloKm == 0 ? null : req.IntervaloKm;
        if (req.IntervaloMeses is not null) tipo.DefaultIntervalMonths = req.IntervaloMeses == 0 ? null : req.IntervaloMeses;
        if (req.Ativo is not null) tipo.IsActive = req.Ativo.Value;

        log.Log(nameof(MaintenanceType), tipo.Id, "manutencao.tipo.atualizado", new
        {
            codigo = tipo.Code,
            antes,
            depois = new { tipo.Name, tipo.DefaultIntervalKm, tipo.DefaultIntervalMonths, tipo.IsActive },
        });
        await uow.CommitAsync(ct);

        return Results.Ok(Mapear(tipo));
    }

    /// <summary>
    /// <c>POST /api/manutencao/tipos/restaurar-padrao</c> — recria SÓ os tipos padrão que faltam
    /// (DOMINIO §6); não mexe no que a oficina ajustou nem apaga tipo nenhum.
    /// </summary>
    private static async Task<IResult> RestaurarPadrao(
        HttpContext ctx, AppDbContext db, IUnitOfWork uow, IActivityLogger log, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Manutencao.EditarIntervalos) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var existentes = await db.MaintenanceTypes.Select(t => t.Code).ToListAsync(ct);
        var novos = MaintenanceSeedDefaults.Faltantes(tenantId, existentes);
        if (novos.Count > 0)
        {
            db.MaintenanceTypes.AddRange(novos);
            log.Log(nameof(MaintenanceType), tenantId, "manutencao.tipos.restaurados",
                new { criados = novos.Select(n => n.Code).ToArray() }, highlight: true);
        }
        await uow.CommitAsync(ct);

        var total = existentes.Count + novos.Count;
        return Results.Ok(new RestaurarPadraoResponse(novos.Count, total));
    }

    // ───────────────────────── Plano do veículo ─────────────────────────

    /// <summary><c>GET /api/manutencao/veiculos/{id}/plano</c> — a tabela da aba "Plano preventivo" (TELAS §3.17).</summary>
    private static async Task<IResult> VerPlano(
        Guid veiculoId, HttpContext ctx, AppDbContext db, IMaintenancePlanCalculator calculadora, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Manutencao.Ver) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        return Results.Ok(await MontarPlanoAsync(tenantId, veiculoId, db, calculadora, ct));
    }

    /// <summary>
    /// <c>PUT /api/manutencao/veiculos/{id}/plano/{tipoId}</c> — a oficina sobrescreve o intervalo deste
    /// veículo (MAN-02, o único lugar de override) ou adia o item. Recalcula na hora.
    /// </summary>
    private static async Task<IResult> AjustarPlano(
        Guid veiculoId, Guid tipoId, AjustarPlanoRequest req, HttpContext ctx, AppDbContext db,
        IMaintenancePlanCalculator calculadora, IActivityLogger log, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Manutencao.EditarIntervalos) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        if (ValidarIntervalos(req.IntervaloKm, req.IntervaloMeses) is { } invalido) return invalido;

        var tipo = await db.MaintenanceTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tipoId, ct);
        if (tipo is null) return Erros.NotFound("Tipo de manutenção não encontrado.");

        if (req.AdiarAte is { } adiar && adiar < DateOnly.FromDateTime(DateTime.UtcNow))
            return Erros.Validacao(new Dictionary<string, string> { ["adiarAte"] = "Escolha uma data futura para adiar o item." });

        var plano = await db.MaintenancePlans.FirstOrDefaultAsync(p => p.VehicleId == veiculoId && p.MaintenanceTypeId == tipoId, ct);
        if (plano is null)
        {
            plano = new MaintenancePlan { TenantId = tenantId, VehicleId = veiculoId, MaintenanceTypeId = tipoId };
            db.MaintenancePlans.Add(plano);
        }

        var antes = new { plano.IntervalKm, plano.IntervalMonths, plano.SnoozedUntil };

        if (req.HerdarDoTipo == true)
        {
            plano.IntervalKm = null;
            plano.IntervalMonths = null;
        }
        else
        {
            if (req.IntervaloKm is not null) plano.IntervalKm = req.IntervaloKm == 0 ? null : req.IntervaloKm;
            if (req.IntervaloMeses is not null) plano.IntervalMonths = req.IntervaloMeses == 0 ? null : req.IntervaloMeses;
        }
        if (req.AdiarAte is not null) plano.SnoozedUntil = req.AdiarAte;
        if (req.Observacao is not null) plano.Notes = string.IsNullOrWhiteSpace(req.Observacao) ? null : req.Observacao.Trim();

        log.Log(nameof(MaintenancePlan), plano.Id, "manutencao.plano.ajustado", new
        {
            veiculoId,
            tipo = tipo.Code,
            antes,
            depois = new { plano.IntervalKm, plano.IntervalMonths, plano.SnoozedUntil },
        });

        await db.SaveChangesAsync(ct);
        await calculadora.RecalcularVeiculoAsync(tenantId, veiculoId, salvar: true, ct);

        return Results.Ok(await MontarPlanoAsync(tenantId, veiculoId, db, calculadora, ct));
    }

    // ───────────────────────── Histórico e registros ─────────────────────────

    /// <summary><c>GET /api/manutencao/veiculos/{id}/historico</c> — linha do tempo por km (MAN-03).</summary>
    private static async Task<IResult> VerHistorico(
        Guid veiculoId, HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Manutencao.Ver) is { } erro) return erro;

        var p = Paginacao.Ler(ctx.Request);
        var query = db.MaintenanceRecords.AsNoTracking()
            .Include(r => r.Type)
            .Where(r => r.VehicleId == veiculoId);

        if (Guid.TryParse(ctx.Request.Query["tipoId"].FirstOrDefault(), out var tipoId))
            query = query.Where(r => r.MaintenanceTypeId == tipoId);

        var total = await query.CountAsync(ct);
        var itens = await query
            .OrderByDescending(r => r.PerformedAt)
            .ThenByDescending(r => r.Mileage ?? 0)
            .Aplicar(p)
            .ToListAsync(ct);

        return Results.Ok(Paginacao.Montar(itens.Select(MapearRegistro).ToList(), total, p));
    }

    /// <summary>
    /// <c>POST /api/manutencao/veiculos/{id}/registros</c> — "fiz em outra oficina" (<c>Source=Declared</c>).
    /// Aceita um tipo (<c>tipoId</c>) ou vários (<c>tipoIds</c>, ex.: óleo + filtro na mesma troca).
    /// </summary>
    private static async Task<IResult> CriarRegistro(
        Guid veiculoId, NovoRegistroRequest req, HttpContext ctx, AppDbContext db,
        IMaintenanceRecordService registros, IMaintenancePlanCalculator calculadora, IActivityLogger log, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Manutencao.RegistrarDeclarado) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var fields = new Dictionary<string, string>();

        var tipoIds = new List<Guid>();
        if (req.TipoId is { } unico && unico != Guid.Empty) tipoIds.Add(unico);
        if (req.TipoIds is not null) tipoIds.AddRange(req.TipoIds.Where(i => i != Guid.Empty));
        tipoIds = tipoIds.Distinct().ToList();
        if (tipoIds.Count == 0) fields["tipoId"] = "Escolha o que foi feito.";

        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var data = req.Data ?? hoje;
        if (data > hoje) fields["data"] = "A data não pode ser no futuro.";
        if (data < hoje.AddYears(-30)) fields["data"] = "Confira a data: está muito antiga.";
        if (req.Km is { } km && (km < 0 || km > 3_000_000)) fields["km"] = "Informe um km entre 0 e 3.000.000.";
        if (fields.Count > 0) return Erros.Validacao(fields);

        var validos = await db.MaintenanceTypes.AsNoTracking()
            .Where(t => tipoIds.Contains(t.Id))
            .Select(t => new { t.Id, t.Code })
            .ToListAsync(ct);
        if (validos.Count == 0)
            return Erros.NotFound("Tipo de manutenção não encontrado.");

        log.Log(nameof(MaintenanceRecord), veiculoId, "manutencao.registro.declarado", new
        {
            veiculoId,
            tipos = validos.Select(v => v.Code).ToArray(),
            data,
            km = req.Km,
            realizadoPor = req.RealizadoPor,
        });

        var criados = await registros.RegistrarVariosAsync(
            tenantId, veiculoId, validos.Select(v => v.Id).ToList(), data, req.Km,
            RecordSource.Declared, req.RealizadoPor, req.Observacao, Usuario.UserId(ctx), recalcular: true, ct);

        var plano = await MontarPlanoAsync(tenantId, veiculoId, db, calculadora, ct);
        return Results.Ok(new RecalculoResponse(criados.Count, plano.Itens.Count, plano.KmProjetado, plano.Itens));
    }

    /// <summary><c>POST /api/manutencao/veiculos/{id}/recalcular</c> — força o RN-30 na hora (botão da ficha).</summary>
    private static async Task<IResult> Recalcular(
        Guid veiculoId, HttpContext ctx, AppDbContext db, IMaintenancePlanCalculator calculadora, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Manutencao.Ver) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        await calculadora.RecalcularVeiculoAsync(tenantId, veiculoId, salvar: true, ct);
        var plano = await MontarPlanoAsync(tenantId, veiculoId, db, calculadora, ct);
        return Results.Ok(new RecalculoResponse(0, plano.Itens.Count, plano.KmProjetado, plano.Itens));
    }

    // ───────────────────────── Vencendo (Radar / lembretes) ─────────────────────────

    /// <summary>
    /// <c>GET /api/manutencao/vencendo?status=Overdue,DueSoon&amp;criticidade=&amp;page=</c> — planos
    /// vencidos/vencendo do tenant, já com o resumo do veículo. É a leitura que o Radar e a tela de
    /// lembretes usam para saber "quem precisa de atenção".
    /// </summary>
    private static async Task<IResult> ListarVencendo(
        HttpContext ctx, AppDbContext db, IVehicleMaintenanceData veiculos, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Manutencao.Ver) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var p = Paginacao.Ler(ctx.Request);

        var status = LerEnums<PlanStatus>(ctx.Request.Query["status"].FirstOrDefault());
        if (status.Count == 0) status = [PlanStatus.Overdue, PlanStatus.DueSoon];
        var criticidades = LerEnums<MaintenanceCriticality>(ctx.Request.Query["criticidade"].FirstOrDefault());

        var query = db.MaintenancePlans.AsNoTracking()
            .Include(x => x.Type)
            .Where(x => status.Contains(x.Status));
        if (criticidades.Count > 0)
            query = query.Where(x => x.Type != null && criticidades.Contains(x.Type.Criticality));
        if (Guid.TryParse(ctx.Request.Query["veiculoId"].FirstOrDefault(), out var veiculoId))
            query = query.Where(x => x.VehicleId == veiculoId);

        var total = await query.CountAsync(ct);
        var planos = await query
            .OrderBy(x => x.Status == PlanStatus.Overdue ? 0 : x.Status == PlanStatus.DueSoon ? 1 : 2)
            .ThenBy(x => x.NextDueAt ?? DateOnly.MaxValue)
            .ThenBy(x => x.Type!.SortOrder)
            .Aplicar(p)
            .ToListAsync(ct);

        var resumos = await veiculos.ResumosAsync(tenantId, planos.Select(x => x.VehicleId).Distinct().ToList(), ct);

        var itens = planos.Select(x =>
        {
            resumos.TryGetValue(x.VehicleId, out var v);
            return new VencendoResponse(
                x.Id, x.VehicleId, v?.Plate, v?.Brand, v?.ModelFamily, v?.ModelYear, v?.CurrentMileage ?? 0,
                x.MaintenanceTypeId, x.Type?.Code ?? string.Empty, x.Type?.Name ?? string.Empty,
                (x.Type?.Criticality ?? MaintenanceCriticality.Engine).ToString(),
                Rotulos.Criticidade(x.Type?.Criticality ?? MaintenanceCriticality.Engine),
                x.NextDueKm, x.NextDueAt, x.Status.ToString(), Rotulos.StatusDoPlano(x.Status),
                x.LastDoneAt, x.LastDoneKm);
        }).ToList();

        return Results.Ok(Paginacao.Montar(itens, total, p));
    }

    // ───────────────────────── Apoio ─────────────────────────

    /// <summary>
    /// Monta a resposta do plano: os itens existentes mais os tipos ativos que ainda não têm plano
    /// (aparecem como "Sem registro", que é exatamente o sinal "não temos registro da correia").
    /// </summary>
    private static async Task<PlanoResponse> MontarPlanoAsync(
        Guid tenantId, Guid veiculoId, AppDbContext db, IMaintenancePlanCalculator calculadora, CancellationToken ct)
    {
        var projecao = await calculadora.ProjetarAsync(tenantId, veiculoId, ct);
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);

        var planos = await db.MaintenancePlans.AsNoTracking()
            .Include(p => p.Type)
            .Where(p => p.VehicleId == veiculoId)
            .ToListAsync(ct);

        var comPlano = planos.Select(p => p.MaintenanceTypeId).ToHashSet();
        var tiposSemPlano = await db.MaintenanceTypes.AsNoTracking()
            .Where(t => t.IsActive && !comPlano.Contains(t.Id))
            .OrderBy(t => t.SortOrder)
            .ToListAsync(ct);

        var itens = new List<ItemDoPlanoResponse>(planos.Count + tiposSemPlano.Count);
        itens.AddRange(planos.Where(p => p.Type is not null).Select(p => MapearItem(p, p.Type!, projecao, hoje)));
        // Tipo sem plano gravado ainda: entra como item virtual "Sem registro" (Id vazio = nada no banco),
        // que é justamente o sinal "não temos registro de troca da correia" que o Radar procura.
        itens.AddRange(tiposSemPlano.Select(t => MapearItem(
            new MaintenancePlan
            {
                Id = Guid.Empty,
                TenantId = tenantId,
                VehicleId = veiculoId,
                MaintenanceTypeId = t.Id,
                Status = PlanStatus.NoRecord,
            },
            t, projecao, hoje)));

        itens = itens
            .OrderBy(i => i.Status switch { nameof(PlanStatus.Overdue) => 0, nameof(PlanStatus.DueSoon) => 1, nameof(PlanStatus.NoRecord) => 2, _ => 3 })
            .ThenBy(i => i.Nome, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return new PlanoResponse(
            veiculoId, projecao.KmProjetado, projecao.MediaDiariaKm, projecao.MediaEstimada,
            projecao.KmBase, projecao.BaseEm, hoje, itens);
    }

    private static ItemDoPlanoResponse MapearItem(MaintenancePlan plano, MaintenanceType tipo, ProjecaoDeKm projecao, DateOnly hoje)
    {
        var intervaloKm = plano.IntervaloKmEfetivo(tipo);
        var intervaloMeses = plano.IntervaloMesesEfetivo(tipo);
        int? faltamKm = plano.NextDueKm is { } k ? k - projecao.KmProjetado : null;
        int? faltamDias = plano.NextDueAt is { } d ? d.DayNumber - hoje.DayNumber : null;

        return new ItemDoPlanoResponse(
            plano.Id,
            tipo.Id,
            tipo.Code,
            tipo.Name,
            tipo.Criticality.ToString(),
            Rotulos.Criticidade(tipo.Criticality),
            intervaloKm,
            intervaloMeses,
            plano.IntervalKm is not null || plano.IntervalMonths is not null,
            plano.LastDoneAt,
            plano.LastDoneKm,
            plano.LastSource.ToString(),
            Rotulos.OrigemDaUltima(plano.LastSource),
            plano.NextDueKm,
            plano.NextDueAt,
            plano.Status.ToString(),
            Rotulos.StatusDoPlano(plano.Status),
            faltamKm,
            faltamDias,
            plano.SnoozedUntil,
            plano.Notes);
    }

    private static TipoResponse Mapear(MaintenanceType t) => new(
        t.Id, t.Code, t.Name, t.DefaultIntervalKm, t.DefaultIntervalMonths,
        t.Criticality.ToString(), Rotulos.Criticidade(t.Criticality),
        t.AppliesToFuel, t.RequiresTimingBelt, t.IsSystemDefault, t.IsActive, t.SortOrder);

    private static RegistroResponse MapearRegistro(MaintenanceRecord r) => new(
        r.Id, r.MaintenanceTypeId, r.Type?.Code ?? string.Empty, r.Type?.Name ?? string.Empty,
        r.PerformedAt, r.Mileage, r.Source.ToString(), Rotulos.OrigemDoRegistro(r.Source),
        r.ServiceOrderId, r.Description, r.PerformedBy, r.Notes);

    /// <summary>Intervalo 0 (ou nulo) desliga a dimensão; fora da faixa é erro de digitação.</summary>
    private static IResult? ValidarIntervalos(int? km, int? meses)
    {
        var fields = new Dictionary<string, string>();
        if (km is { } k && k != 0 && (k < 500 || k > 500_000))
            fields["intervaloKm"] = "Informe um intervalo entre 500 e 500.000 km (ou 0 para o item não vencer por km).";
        if (meses is { } m && m != 0 && (m < 1 || m > 240))
            fields["intervaloMeses"] = "Informe um intervalo entre 1 e 240 meses (ou 0 para o item não vencer por tempo).";
        return fields.Count > 0 ? Erros.Validacao(fields) : null;
    }

    /// <summary>Lê <c>?status=Overdue,DueSoon</c> como lista de enum, ignorando valor desconhecido.</summary>
    private static List<TEnum> LerEnums<TEnum>(string? valor) where TEnum : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(valor)) return [];
        var lista = new List<TEnum>();
        foreach (var parte in valor.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (Enum.TryParse<TEnum>(parte, ignoreCase: true, out var e)) lista.Add(e);
        return lista;
    }
}
