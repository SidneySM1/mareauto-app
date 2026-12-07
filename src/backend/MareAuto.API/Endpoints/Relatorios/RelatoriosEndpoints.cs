using System.Text.Json;
using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Reports;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;

namespace MareAuto.API.Endpoints.Relatorios;

/// <summary>
/// <c>/api/relatorios</c> (API §20; TELAS §3.24; REL-02/REL-03). Um cartão por rota, todas com o
/// MESMO seletor de período (<c>de</c>, <c>ate</c>, <c>agrupar</c>) e todas com <c>/csv</c>.
///
/// ── RECORTE POR PAPEL, ALÉM DA PERMISSÃO ───────────────────────────────────
/// <c>relatorios.gerencial</c> é "✓ ✓ — ✓(Radar) — — ✓(financeiro) —" em REQUISITOS §3: o Comercial
/// tem a permissão só para o funil do Radar e o Financeiro só para a parte de dinheiro. A chave
/// sozinha abriria a folha de produtividade da equipe para o Comercial, então o recorte é feito
/// rota por rota em <see cref="ExigirRelatorio"/> — mesma lição que o módulo financeiro registrou
/// em API §18 ("restrições de papel são no endpoint, não só na permissão").
///
/// Módulo desligado devolve <c>403 modulo_desligado</c> (API §0), e não uma página de zeros: uma
/// oficina sem financeiro não tem faturamento zero, tem outra forma de trabalhar.
/// </summary>
public sealed class RelatoriosEndpoints : IEndpointModule
{
    /// <summary>Chaves de relatório aceitas na rota de CSV (e nomes dos cartões de TELAS §3.24).</summary>
    public static readonly string[] Chaves =
        ["faturamento", "os", "mecanicos", "clientes", "catalogo", "radar", "financeiro", "estoque", "resumos"];

    /// <summary>Quantas linhas de histórico de resumo a tela traz por vez.</summary>
    public const int ResumosPorPagina = 30;

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/relatorios")
            .WithTags("Relatórios")
            .RequireAuthorization()
            .RequireRateLimiting(LimiteDeRequisicoes.Api);

        g.MapGet("/disponiveis", Disponiveis);
        g.MapGet("/faturamento", Faturamento);
        g.MapGet("/os", Os);
        g.MapGet("/mecanicos", Mecanicos);
        g.MapGet("/clientes", Clientes);
        g.MapGet("/catalogo", Catalogo);
        g.MapGet("/radar", Radar);
        g.MapGet("/financeiro", Financeiro);
        g.MapGet("/estoque", Estoque);
        g.MapGet("/resumos", Resumos);
        g.MapPost("/resumos/enviar-agora", EnviarResumoAgora);
        g.MapGet("/{relatorio}/csv", ExportarCsv);
    }

    // ───────────────────────── Quais cartões este usuário vê ─────────────────────────

    /// <summary>
    /// <c>GET /api/relatorios/disponiveis</c> — ACRÉSCIMO a API §20, para a tela não precisar
    /// reimplementar o recorte de papel nem adivinhar as flags: devolve as chaves que este usuário
    /// pode abrir. Sem isto, o Comercial veria nove cartões e levaria 403 em oito.
    /// </summary>
    private static async Task<IResult> Disponiveis(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Relatorios.Gerencial) is { } erro) return erro;

        var settings = await SettingsAsync(db, Usuario.Tenant(ctx), ct);
        var permitidas = Chaves
            .Where(c => ExigirRelatorio(ctx, c) is null && ModuloLigado(c, settings))
            .Select(c => new { chave = c, nome = Rotulos.NomeDoRelatorio(c) })
            .ToList();

        return Results.Ok(new
        {
            relatorios = permitidas,
            modulos = new
            {
                financeiro = settings.FinanceEnabled,
                estoque = settings.StockEnabled,
                radar = settings.RadarEnabled,
                pesquisa = settings.SurveyEnabled,
            },
        });
    }

    // ───────────────────────── Cartões ─────────────────────────

    private static async Task<IResult> Faturamento(HttpContext ctx, AppDbContext db, IReportsService relatorios, CancellationToken ct)
    {
        var (erro, periodo) = await AbrirAsync(ctx, db, "faturamento", ct);
        if (erro is not null) return erro;
        return Results.Ok(await relatorios.FaturamentoAsync(Usuario.Tenant(ctx), periodo!, ct));
    }

    private static async Task<IResult> Os(HttpContext ctx, AppDbContext db, IReportsService relatorios, CancellationToken ct)
    {
        var (erro, periodo) = await AbrirAsync(ctx, db, "os", ct);
        if (erro is not null) return erro;
        return Results.Ok(RelatoriosMapas.Os(await relatorios.OsAsync(Usuario.Tenant(ctx), periodo!, ct)));
    }

    private static async Task<IResult> Mecanicos(HttpContext ctx, AppDbContext db, IReportsService relatorios, CancellationToken ct)
    {
        var (erro, periodo) = await AbrirAsync(ctx, db, "mecanicos", ct);
        if (erro is not null) return erro;
        var linhas = await relatorios.MecanicosAsync(Usuario.Tenant(ctx), periodo!, ct);
        return Results.Ok(new { periodo = periodo!.Rotulo(), itens = linhas });
    }

    private static async Task<IResult> Clientes(HttpContext ctx, AppDbContext db, IReportsService relatorios, CancellationToken ct)
    {
        var (erro, periodo) = await AbrirAsync(ctx, db, "clientes", ct);
        if (erro is not null) return erro;
        return Results.Ok(await relatorios.ClientesAsync(Usuario.Tenant(ctx), periodo!, ct));
    }

    private static async Task<IResult> Catalogo(HttpContext ctx, AppDbContext db, IReportsService relatorios, CancellationToken ct)
    {
        var (erro, periodo) = await AbrirAsync(ctx, db, "catalogo", ct);
        if (erro is not null) return erro;
        return Results.Ok(await relatorios.CatalogoAsync(Usuario.Tenant(ctx), periodo!, ct));
    }

    private static async Task<IResult> Radar(HttpContext ctx, AppDbContext db, IReportsService relatorios, CancellationToken ct)
    {
        var (erro, periodo) = await AbrirAsync(ctx, db, "radar", ct);
        if (erro is not null) return erro;
        var funil = await relatorios.FunilDoRadarAsync(Usuario.Tenant(ctx), periodo!, ct);
        return Results.Ok(new { periodo = periodo!.Rotulo(), funil = RelatoriosMapas.Funil(funil) });
    }

    private static async Task<IResult> Financeiro(HttpContext ctx, AppDbContext db, IReportsService relatorios, CancellationToken ct)
    {
        var (erro, periodo) = await AbrirAsync(ctx, db, "financeiro", ct);
        if (erro is not null) return erro;
        return Results.Ok(RelatoriosMapas.Financeiro(await relatorios.FinanceiroAsync(Usuario.Tenant(ctx), periodo!, ct)));
    }

    private static async Task<IResult> Estoque(HttpContext ctx, AppDbContext db, IReportsService relatorios, CancellationToken ct)
    {
        var (erro, periodo) = await AbrirAsync(ctx, db, "estoque", ct);
        if (erro is not null) return erro;
        return Results.Ok(await relatorios.EstoqueAsync(Usuario.Tenant(ctx), periodo!, ct));
    }

    // ───────────────────────── Resumos (P2) ─────────────────────────

    /// <summary><c>GET /api/relatorios/resumos</c> — histórico de <c>ScheduledReportRun</c>.</summary>
    private static async Task<IResult> Resumos(HttpContext ctx, ISummaryService resumos, CancellationToken ct)
    {
        if (ExigirRelatorio(ctx, "resumos") is { } erro) return erro;

        var limite = int.TryParse(ctx.Request.Query["limite"], out var l) ? l : ResumosPorPagina;
        var linhas = await resumos.HistoricoAsync(Usuario.Tenant(ctx), limite, ct);
        return Results.Ok(new { itens = linhas.Select(ParaDto).ToList() });
    }

    /// <summary>
    /// <c>POST /api/relatorios/resumos/enviar-agora</c> — manda o resumo do dia na hora
    /// (<c>{"tipo":"diario"|"semanal"}</c>, padrão diário). Reenvia mesmo se já saiu: quem clica
    /// está pedindo de propósito, e o serviço ignora o dedupe nesse caso.
    /// </summary>
    private static async Task<IResult> EnviarResumoAgora(HttpContext ctx, AppDbContext db, ISummaryService resumos,
        PedidoDeResumo? corpo, CancellationToken ct)
    {
        if (ExigirRelatorio(ctx, "resumos") is { } erro) return erro;

        var tenantId = Usuario.Tenant(ctx);
        var timezone = await db.Tenants.AsNoTracking()
            .Where(t => t.Id == tenantId).Select(t => t.Timezone).FirstOrDefaultAsync(ct);
        var hoje = DateOnly.FromDateTime(FusoHorario.AgoraLocal(timezone));

        var semanal = string.Equals(corpo?.Tipo, "semanal", StringComparison.OrdinalIgnoreCase);
        var resultado = semanal
            ? await resumos.EnviarSemanalAsync(tenantId, hoje, manual: true, ct)
            : await resumos.EnviarDiarioAsync(tenantId, hoje, manual: true, ct);

        return Results.Ok(new EnvioDeResumoDto(resultado.Enviado, resultado.Motivo, resultado.Dia));
    }

    /// <summary>Corpo de <c>POST /resumos/enviar-agora</c>.</summary>
    public sealed record PedidoDeResumo(string? Tipo);

    // ───────────────────────── CSV ─────────────────────────

    /// <summary>
    /// <c>GET /api/relatorios/{relatorio}/csv</c> — mesmos filtros do cartão, mesma permissão, saída
    /// <c>text/csv</c> com BOM e <c>;</c> (ver <see cref="CsvDeRelatorio"/>).
    /// </summary>
    private static async Task<IResult> ExportarCsv(string relatorio, HttpContext ctx, AppDbContext db,
        IReportsService relatorios, ISummaryService resumos, CancellationToken ct)
    {
        var chave = relatorio.ToLowerInvariant();
        if (!Chaves.Contains(chave))
            return Erros.NotFound($"Relatório '{relatorio}' não existe.");

        var (erro, periodo) = await AbrirAsync(ctx, db, chave, ct);
        if (erro is not null) return erro;

        var tenantId = Usuario.Tenant(ctx);
        var csv = chave switch
        {
            "faturamento" => CsvDeRelatorio.Faturamento(await relatorios.FaturamentoAsync(tenantId, periodo!, ct)),
            "os" => CsvDeRelatorio.Os(await relatorios.OsAsync(tenantId, periodo!, ct)),
            "mecanicos" => CsvDeRelatorio.Mecanicos(await relatorios.MecanicosAsync(tenantId, periodo!, ct)),
            "clientes" => CsvDeRelatorio.Clientes(await relatorios.ClientesAsync(tenantId, periodo!, ct)),
            "catalogo" => CsvDeRelatorio.Catalogo(await relatorios.CatalogoAsync(tenantId, periodo!, ct)),
            "radar" => CsvDeRelatorio.Radar(await relatorios.FunilDoRadarAsync(tenantId, periodo!, ct)),
            "financeiro" => CsvDeRelatorio.Financeiro(await relatorios.FinanceiroAsync(tenantId, periodo!, ct)),
            "estoque" => CsvDeRelatorio.Estoque(await relatorios.EstoqueAsync(tenantId, periodo!, ct)),
            _ => CsvDeRelatorio.Resumos(await resumos.HistoricoAsync(tenantId, 200, ct)),
        };

        ctx.Response.Headers[HeaderNames.ContentDisposition] =
            $"attachment; filename=\"{CsvDeRelatorio.NomeDoArquivo(chave, periodo!)}\"";

        return Results.Text(csv, "text/csv", System.Text.Encoding.UTF8);
    }

    // ───────────────────────── Permissão, flag e período ─────────────────────────

    /// <summary>
    /// Abre um relatório: confere permissão, flag de módulo e lê o período no fuso da oficina.
    /// Devolve <c>(erro, null)</c> ou <c>(null, periodo)</c> — um só lugar para as três guardas,
    /// porque esquecer uma delas em uma das nove rotas seria um vazamento silencioso.
    /// </summary>
    private static async Task<(IResult? Erro, PeriodoDeRelatorio? Periodo)> AbrirAsync(
        HttpContext ctx, AppDbContext db, string relatorio, CancellationToken ct)
    {
        if (ExigirRelatorio(ctx, relatorio) is { } erro) return (erro, null);

        var tenantId = Usuario.Tenant(ctx);
        var settings = await SettingsAsync(db, tenantId, ct);
        if (!ModuloLigado(relatorio, settings))
            return (Erros.ModuloDesligado(Rotulos.Modulo(relatorio)), null);

        var timezone = await db.Tenants.AsNoTracking()
            .Where(t => t.Id == tenantId).Select(t => t.Timezone).FirstOrDefaultAsync(ct);

        var q = ctx.Request.Query;
        return (null, PeriodoDeRelatorio.Ler(q["de"], q["ate"], q["agrupar"], timezone));
    }

    /// <summary>
    /// A permissão <c>relatorios.gerencial</c> mais o recorte de papel de REQUISITOS §3.
    /// Público e <c>static</c> para o teste cobrir a matriz sem subir HTTP.
    /// </summary>
    public static IResult? ExigirRelatorio(HttpContext ctx, string relatorio)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Relatorios.Gerencial) is { } erro) return erro;
        return PodeVerRelatorio(Usuario.Papel(ctx), relatorio)
            ? null
            : Erros.Forbidden("Este relatório não é do seu perfil de acesso.");
    }

    /// <summary>
    /// Quem vê o quê: Dono e Gerente veem tudo; Comercial só o funil do Radar; Financeiro só a parte
    /// de dinheiro (financeiro e faturamento — faturamento É a parte de dinheiro, e sem ele o
    /// Financeiro abriria a tela de Relatórios com um cartão só e nenhuma receita).
    /// </summary>
    public static bool PodeVerRelatorio(UserRole? papel, string relatorio) => papel switch
    {
        UserRole.Sales => relatorio == "radar",
        UserRole.Finance => relatorio is "financeiro" or "faturamento",
        _ => true,
    };

    /// <summary>Cartão que depende de módulo opcional (REQUISITOS §1).</summary>
    private static bool ModuloLigado(string relatorio, TenantSettings settings) => relatorio switch
    {
        "financeiro" or "faturamento" => relatorio == "faturamento" || settings.FinanceEnabled,
        "estoque" => settings.StockEnabled,
        "radar" => settings.RadarEnabled,
        _ => true,
    };

    private static async Task<TenantSettings> SettingsAsync(AppDbContext db, Guid tenantId, CancellationToken ct) =>
        await db.TenantSettings.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct)
        ?? new TenantSettings { TenantId = tenantId };

    /// <summary>
    /// O <c>SummaryJson</c> volta como mapa de texto, e não como JSON cru: a tela de histórico só
    /// precisa mostrar "Recebido: R$ 1.234,56" linha por linha, e devolver JSON dentro de JSON
    /// obrigaria o front a dar dois parses.
    /// </summary>
    private static ResumoEnviadoDto ParaDto(ResumoEnviado r)
    {
        var mapa = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            using var doc = JsonDocument.Parse(r.ResumoJson);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in doc.RootElement.EnumerateObject())
                    mapa[p.Name] = p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? string.Empty : p.Value.ToString();
            }
        }
        catch (JsonException)
        {
            // Histórico com JSON estragado não derruba a tela: a linha aparece sem o detalhe.
        }

        return new ResumoEnviadoDto(r.Id, r.Chave, r.Rotulo, r.Dia, r.EnviadoEm, r.Destino, mapa);
    }
}
