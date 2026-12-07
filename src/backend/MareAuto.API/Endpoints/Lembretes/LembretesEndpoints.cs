using System.Globalization;
using MareAuto.API.Common;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Reminders;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Lembretes;

/// <summary>
/// <c>/api/lembretes</c> (API §13; TELAS §3.22; LEM-01/LEM-02) — a fila do dia: quem precisa de um
/// contato hoje, por quê, e o que fazer a respeito.
///
/// Três coisas desta tela que o código tem de sustentar:
/// <list type="number">
///   <item><b>"hoje" inclui o atrasado.</b> Uma fila que esconde o lembrete de ontem porque ninguém
///   tratou é uma fila que perde cliente. O filtro <c>data=hoje</c> traz vencimento ≤ hoje;
///   <c>atrasados</c> traz só o que passou;</item>
///   <item><b>os chips contam o RECORTE, não a página</b> — número de chip que muda ao virar a
///   página não serve para decidir nada;</item>
///   <item><b>"Enviar agora" devolve o que aconteceu de verdade</b>: o horário agendado pela janela
///   de envio, ou o motivo da supressão (sem consentimento, opt-out, teto semanal de marketing).
///   Dizer "enviado" quando a mensagem foi suprimida esconderia o problema de quem pode resolvê-lo.</item>
/// </list>
///
/// Quem GERA os lembretes automáticos são os seis <c>IScheduledJob</c> deste módulo, executados pelo
/// <c>SchedulerWorker</c> da fundação. Nenhum endpoint aqui gera lembrete automático — a criação
/// manual é só do tipo <c>Custom</c>.
/// </summary>
public sealed class LembretesEndpoints : IEndpointModule
{
    /// <summary>Teto de lembretes lidos para os contadores dos chips (do recorte, não da página).</summary>
    private const int TetoDeContadores = 5000;

    /// <summary>Quantos dias à frente o filtro <c>data=semana</c> abrange.</summary>
    private const int DiasDaSemana = 7;

    /// <summary>Hora local padrão de um lembrete manual criado só com a data (sem hora).</summary>
    private static readonly TimeOnly HoraPadraoDoManual = new(9, 0);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/lembretes")
            .WithTags("Lembretes")
            .RequireAuthorization();

        g.MapGet("/", Listar);
        g.MapPost("/", Criar);
        g.MapPost("/enviar-lote", EnviarLote);
        g.MapPost("/{id:guid}/enviar", Enviar);
        g.MapPost("/{id:guid}/adiar", Adiar);
        g.MapPost("/{id:guid}/concluir", Concluir);
        g.MapPost("/{id:guid}/cancelar", Cancelar);
    }

    // ───────────────────────── Fila (TELAS §3.22) ─────────────────────────

    /// <summary>
    /// <c>GET /api/lembretes?data=hoje&amp;tipo=&amp;status=&amp;clienteId=&amp;veiculoId=</c> —
    /// paginado, com os contadores dos chips. <c>clienteId</c>/<c>veiculoId</c> alimentam a ficha do
    /// cliente (TELAS §3.14) e a do veículo (§3.17).
    /// </summary>
    private static async Task<IResult> Listar(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Lembretes.Ver) is { } erro) return erro;

        var tenantId = Usuario.Tenant(ctx);
        var pagina = Paginacao.Ler(ctx.Request);
        var filtro = LerFiltro(ctx.Request);
        var fuso = await FusoAsync(db, tenantId, ct);
        var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, fuso));

        var consulta = db.Reminders.AsNoTracking().AsQueryable();

        if (filtro.ClienteId is { } clienteId) consulta = consulta.Where(r => r.CustomerId == clienteId);
        if (filtro.VeiculoId is { } veiculoId) consulta = consulta.Where(r => r.VehicleId == veiculoId);
        if (filtro.OsId is { } osId) consulta = consulta.Where(r => r.ServiceOrderId == osId);
        if (filtro.ResponsavelId is { } responsavelId) consulta = consulta.Where(r => r.AssignedUserId == responsavelId);

        if (!string.IsNullOrWhiteSpace(pagina.Q))
        {
            // `ToUpper` dos dois lados: LIKE é sensível a maiúsculas no PostgreSQL (não no SQLite).
            var alvo = pagina.Q.ToUpperInvariant();
            consulta = consulta.Where(r => r.Message != null && r.Message.ToUpper().Contains(alvo));
        }

        // Contadores dos chips: o recorte SEM os filtros de tipo, situação e data.
        var doRecorte = await consulta
            .OrderByDescending(r => r.CreatedAt)
            .Take(TetoDeContadores)
            .Select(r => new { r.Type, r.Status, r.DueAt, r.OutboxMessageId })
            .ToListAsync(ct);

        // Só o que está NA FILA interessa ao contador de suprimidos (é o que rende telefonema), e é
        // o que mantém o `IN` desta consulta pequeno mesmo com 5.000 linhas no recorte.
        var suprimidos = await SuprimidosAsync(db, tenantId,
            doRecorte.Where(r => r.Status is ReminderStatus.Pending or ReminderStatus.Snoozed)
                .Select(r => r.OutboxMessageId), ct);

        var contadores = Contar(doRecorte.Select(r =>
            (r.Type, r.Status, DiaLocal(r.DueAt, fuso), r.OutboxMessageId is { } m && suprimidos.Contains(m))), hoje);

        if (filtro.Tipos.Count > 0) consulta = consulta.Where(r => filtro.Tipos.Contains(r.Type));
        if (filtro.Situacoes.Count > 0) consulta = consulta.Where(r => filtro.Situacoes.Contains(r.Status));

        consulta = AplicarData(consulta, filtro, hoje, fuso);

        var total = await consulta.CountAsync(ct);

        // Atrasado no topo e, dentro do dia, o mais antigo primeiro: é a ordem em que se liga.
        var ordenada = filtro.Escopo == EscopoDeData.Historico
            ? consulta.OrderByDescending(r => r.DueAt).ThenByDescending(r => r.CreatedAt)
            : consulta.OrderBy(r => r.DueAt).ThenBy(r => r.CreatedAt);

        var lembretes = await ordenada.Aplicar(pagina).ToListAsync(ct);
        var contexto = await LembretesMapas.CarregarAsync(db, lembretes, TelefoneCompleto(ctx), fuso, ct);

        return Results.Ok(new LembretesResposta(
            lembretes.Select(r => LembretesMapas.Item(r, contexto)).ToList(),
            total, pagina.Page, pagina.PageSize, contadores));
    }

    // ───────────────────────── Lembrete manual (LEM-02) ─────────────────────────

    /// <summary>
    /// <c>POST /api/lembretes</c> — lembrete livre com data, canal, texto e responsável. Só o tipo
    /// <c>Custom</c>: os automáticos nascem dos jobs, com chave de dedupe própria, e criar um deles
    /// na mão furaria justamente a trava que impede mensagem repetida no WhatsApp do cliente.
    /// </summary>
    private static async Task<IResult> Criar(NovoLembreteRequest req, HttpContext ctx, AppDbContext db,
        IReminderService servico, IUnitOfWork uow, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Lembretes.Editar) is { } erro) return erro;

        if (req.ClienteId == Guid.Empty)
            return Erros.BadRequest("Escolha o cliente do lembrete.");

        if (!string.IsNullOrWhiteSpace(req.Tipo)
            && !req.Tipo.Equals(nameof(ReminderType.Custom), StringComparison.OrdinalIgnoreCase))
            return Erros.BadRequest(
                "Só é possível criar lembrete manual (tipo \"Custom\"). Os outros são gerados pelo sistema.",
                Erros.Codigos.OperacaoInvalida);

        if (!Enum.TryParse<ReminderChannel>(req.Canal ?? nameof(ReminderChannel.WhatsApp), ignoreCase: true, out var canal))
            return Erros.BadRequest("Canal desconhecido. Use \"WhatsApp\", \"InApp\" ou \"Both\".");

        var tenantId = Usuario.Tenant(ctx);
        var fuso = await FusoAsync(db, tenantId, ct);

        var (vencimento, falhaDeData) = LerVencimento(req.Vencimento, fuso);
        if (falhaDeData is not null) return Erros.Validacao(new Dictionary<string, string> { ["vencimento"] = falhaDeData });

        var (lembrete, falha) = await servico.CriarManualAsync(new PedidoDeLembreteManual(
            TenantId: tenantId,
            CustomerId: req.ClienteId,
            VencimentoUtc: vencimento,
            Canal: canal,
            Mensagem: req.Mensagem,
            VehicleId: req.VeiculoId,
            ResponsavelId: req.ResponsavelId,
            AtorId: Usuario.UserId(ctx),
            AtorNome: Usuario.Nome(ctx)), ct);

        if (falha is not null) return Falha(falha);

        await uow.CommitAsync(ct);

        var contexto = await LembretesMapas.CarregarAsync(db, [lembrete!], TelefoneCompleto(ctx), fuso, ct);
        return Results.Created($"/api/lembretes/{lembrete!.Id}", LembretesMapas.Item(lembrete, contexto));
    }

    // ───────────────────────── Envio (API §13) ─────────────────────────

    /// <summary>
    /// <c>POST /api/lembretes/{id}/enviar</c> — "enviar agora". Respeita consentimento e janela
    /// (devolve <c>agendadaPara</c>) e IGNORA dedupe, porque foi uma pessoa que pediu
    /// (NOTIFICACOES §5 item 6). Nunca ignora opt-out.
    /// </summary>
    private static async Task<IResult> Enviar(Guid id, HttpContext ctx, AppDbContext db,
        IReminderService servico, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Lembretes.Editar) is { } erro) return erro;

        var tenantId = Usuario.Tenant(ctx);
        var resultados = await servico.DespacharAsync(tenantId, [id],
            Usuario.UserId(ctx), Usuario.Nome(ctx), ct);

        var item = resultados.FirstOrDefault();
        if (item is null) return Erros.NotFound("Lembrete não encontrado.");

        if (item.Code is { } code)
            return Falha(new LembreteErro(code, item.Erro ?? "Não foi possível enviar este lembrete."));

        return Results.Ok(Resposta(item));
    }

    /// <summary>
    /// <c>POST /api/lembretes/enviar-lote</c> — seleção múltipla da tela. Devolve POR ITEM o que
    /// aconteceu (API §13): a recepção precisa ver quais saíram, quais foram suprimidos e por quê.
    /// Lote parcial é sucesso: um cliente sem consentimento não impede os outros 19.
    /// </summary>
    private static async Task<IResult> EnviarLote(EnviarLoteRequest req, HttpContext ctx,
        IReminderService servico, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Lembretes.Editar) is { } erro) return erro;

        var ids = (req.Ids ?? []).Where(i => i != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0) return Erros.BadRequest("Selecione pelo menos um lembrete.");
        if (ids.Count > ReminderService.MaximoPorLote)
            return Erros.BadRequest($"Envie no máximo {ReminderService.MaximoPorLote} lembretes por vez.");

        var resultados = await servico.DespacharAsync(Usuario.Tenant(ctx), ids,
            Usuario.UserId(ctx), Usuario.Nome(ctx), ct);

        var itens = resultados.Select(Resposta).ToList();

        return Results.Ok(new EnvioEmLoteResposta(
            itens,
            Enviados: itens.Count(i => i.Code is null && i.MotivoSupressao is null && i.AgendadaPara is not null),
            Suprimidos: itens.Count(i => i.MotivoSupressao is not null),
            Falhas: itens.Count(i => i.Code is not null)));
    }

    // ───────────────────────── Ações da fila ─────────────────────────

    /// <summary><c>POST /api/lembretes/{id}/adiar</c> — <c>{dias}</c> (corpo ausente vale 1 dia).</summary>
    private static async Task<IResult> Adiar(Guid id, AdiarLembreteRequest? req, HttpContext ctx, AppDbContext db,
        IReminderService servico, IUnitOfWork uow, CancellationToken ct) =>
        await Mutar(ctx, db, uow, TelefoneCompleto(ctx),
            (tenantId, ator, nome) => servico.AdiarAsync(tenantId, id, req?.Dias ?? 1, ator, nome, ct), ct);

    /// <summary><c>POST /api/lembretes/{id}/concluir</c> — resolvido no telefone ou no balcão.</summary>
    private static async Task<IResult> Concluir(Guid id, HttpContext ctx, AppDbContext db,
        IReminderService servico, IUnitOfWork uow, CancellationToken ct) =>
        await Mutar(ctx, db, uow, TelefoneCompleto(ctx),
            (tenantId, ator, nome) => servico.ConcluirAsync(tenantId, id, ator, nome, ct), ct);

    /// <summary><c>POST /api/lembretes/{id}/cancelar</c> — descartado.</summary>
    private static async Task<IResult> Cancelar(Guid id, CancelarLembreteRequest? req, HttpContext ctx, AppDbContext db,
        IReminderService servico, IUnitOfWork uow, CancellationToken ct) =>
        await Mutar(ctx, db, uow, TelefoneCompleto(ctx),
            (tenantId, ator, nome) => servico.CancelarAsync(tenantId, id, req?.Motivo, ator, nome, ct), ct);

    /// <summary>Adiar, concluir e cancelar só diferem na chamada: permissão, commit e DTO são iguais.</summary>
    private static async Task<IResult> Mutar(HttpContext ctx, AppDbContext db, IUnitOfWork uow, bool telefoneCompleto,
        Func<Guid, Guid?, string?, Task<(Reminder? Lembrete, LembreteErro? Erro)>> acao, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Lembretes.Editar) is { } erro) return erro;

        var tenantId = Usuario.Tenant(ctx);
        var (lembrete, falha) = await acao(tenantId, Usuario.UserId(ctx), Usuario.Nome(ctx));
        if (falha is not null) return Falha(falha);

        await uow.CommitAsync(ct);

        var fuso = await FusoAsync(db, tenantId, ct);
        var contexto = await LembretesMapas.CarregarAsync(db, [lembrete!], telefoneCompleto, fuso, ct);
        return Results.Ok(LembretesMapas.Item(lembrete!, contexto));
    }

    // ───────────────────────── Filtro ─────────────────────────

    /// <summary>Escopo de data da fila (<c>data=</c> de API §13).</summary>
    private enum EscopoDeData
    {
        /// <summary>Na fila com vencimento até hoje — INCLUI o atrasado.</summary>
        Hoje,

        /// <summary>Só o que venceu e ninguém tratou.</summary>
        Atrasados,

        /// <summary>Até 7 dias à frente.</summary>
        Semana,

        /// <summary>Um dia específico.</summary>
        Dia,

        /// <summary>Sem recorte de data; mais recente primeiro.</summary>
        Historico,
    }

    private sealed record Filtro(
        EscopoDeData Escopo,
        DateOnly? Dia,
        IReadOnlyCollection<ReminderType> Tipos,
        IReadOnlyCollection<ReminderStatus> Situacoes,
        Guid? ClienteId,
        Guid? VeiculoId,
        Guid? OsId,
        Guid? ResponsavelId);

    private static Filtro LerFiltro(HttpRequest req)
    {
        var q = req.Query;
        var data = (q["data"].FirstOrDefault() ?? "hoje").Trim().ToLowerInvariant();

        var (escopo, dia) = data switch
        {
            "" or "hoje" => (EscopoDeData.Hoje, (DateOnly?)null),
            "atrasados" or "atrasado" => (EscopoDeData.Atrasados, null),
            "semana" => (EscopoDeData.Semana, null),
            "todos" or "historico" or "histórico" => (EscopoDeData.Historico, null),
            _ => DateOnly.TryParseExact(data, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                ? (EscopoDeData.Dia, d)
                : (EscopoDeData.Hoje, null),
        };

        return new Filtro(
            escopo,
            dia,
            Lista<ReminderType>(q["tipo"].FirstOrDefault()),
            Lista<ReminderStatus>(q["status"].FirstOrDefault()),
            Guid.TryParse(q["clienteId"], out var c) ? c : null,
            Guid.TryParse(q["veiculoId"], out var v) ? v : null,
            Guid.TryParse(q["osId"], out var o) ? o : null,
            Guid.TryParse(q["responsavelId"], out var u) ? u : null);
    }

    /// <summary>Uma ou várias opções separadas por vírgula (<c>status=Pending,Snoozed</c>).</summary>
    private static IReadOnlyCollection<TEnum> Lista<TEnum>(string? valor) where TEnum : struct, Enum =>
        (valor ?? string.Empty)
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(v => Enum.TryParse<TEnum>(v, ignoreCase: true, out var e) && Enum.IsDefined(e) ? e : (TEnum?)null)
        .Where(e => e is not null)
        .Select(e => e!.Value)
        .Distinct()
        .ToList();

    /// <summary>
    /// Recorte de data. Os três escopos de fila (<c>hoje</c>, <c>atrasados</c>, <c>semana</c>) também
    /// recortam por SITUAÇÃO quando a query não pediu uma: fila é o que está em aberto.
    /// </summary>
    private static IQueryable<Reminder> AplicarData(IQueryable<Reminder> consulta, Filtro filtro,
        DateOnly hoje, TimeZoneInfo fuso)
    {
        if (filtro.Escopo == EscopoDeData.Historico) return consulta;

        if (filtro.Situacoes.Count == 0)
            consulta = consulta.Where(r => r.Status == ReminderStatus.Pending || r.Status == ReminderStatus.Snoozed);

        // Os limites saem para variáveis ANTES do Where: chamada de método dentro da expressão não
        // é traduzível para SQL (viraria avaliação no cliente, ou exceção).
        var dia = filtro.Dia ?? hoje;
        var inicioDoDia = Utc(dia, fuso);
        var fimDoDia = Utc(dia.AddDays(1), fuso);
        var inicioDeHoje = Utc(hoje, fuso);
        var fimDeHoje = Utc(hoje.AddDays(1), fuso);
        var fimDaSemana = Utc(hoje.AddDays(DiasDaSemana + 1), fuso);

        return filtro.Escopo switch
        {
            EscopoDeData.Hoje => consulta.Where(r => r.DueAt < fimDeHoje),
            EscopoDeData.Atrasados => consulta.Where(r => r.DueAt < inicioDeHoje),
            EscopoDeData.Semana => consulta.Where(r => r.DueAt < fimDaSemana),
            EscopoDeData.Dia => consulta.Where(r => r.DueAt >= inicioDoDia && r.DueAt < fimDoDia),
            _ => consulta,
        };
    }

    private static ContadoresDeLembrete Contar(
        IEnumerable<(ReminderType Tipo, ReminderStatus Status, DateOnly Dia, bool Suprimido)> itens, DateOnly hoje)
    {
        var lista = itens.ToList();
        var naFila = lista.Where(i => i.Status is ReminderStatus.Pending or ReminderStatus.Snoozed).ToList();

        return new ContadoresDeLembrete(
            PorTipo: naFila.GroupBy(i => i.Tipo).ToDictionary(g => g.Key.ToString(), g => g.Count()),
            NaFila: naFila.Count,
            Atrasados: naFila.Count(i => i.Dia < hoje),
            Hoje: naFila.Count(i => i.Dia == hoje),
            Enviados: lista.Count(i => i.Status == ReminderStatus.Sent),
            Concluidos: lista.Count(i => i.Status == ReminderStatus.Done),
            Cancelados: lista.Count(i => i.Status == ReminderStatus.Cancelled),
            Suprimidos: naFila.Count(i => i.Suprimido));
    }

    private static async Task<HashSet<Guid>> SuprimidosAsync(AppDbContext db, Guid tenantId,
        IEnumerable<Guid?> mensagemIds, CancellationToken ct)
    {
        var ids = mensagemIds.Where(m => m is not null).Select(m => m!.Value).Distinct().ToList();
        if (ids.Count == 0) return [];

        var suprimidas = await db.OutboxMessages.AsNoTracking()
            .Where(m => m.TenantId == tenantId && ids.Contains(m.Id) && m.Status == OutboxStatus.Suppressed)
            .Select(m => m.Id)
            .ToListAsync(ct);

        return suprimidas.ToHashSet();
    }

    // ───────────────────────── Apoio ─────────────────────────

    /// <summary>
    /// <c>vencimento</c> aceita <c>"2026-12-20"</c> (dia na oficina, às 09:00 locais) ou um instante
    /// ISO-8601 completo. Sem valor, vale hoje às 09:00 locais. Data no passado é recusada: lembrete
    /// que já venceu ao nascer entra na fila como atrasado e confunde quem atende.
    /// </summary>
    private static (DateTime Utc, string? Erro) LerVencimento(string? valor, TimeZoneInfo fuso)
    {
        var agoraLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, fuso);

        DateTime utc;
        if (string.IsNullOrWhiteSpace(valor))
        {
            utc = ParaUtc(DateOnly.FromDateTime(agoraLocal).ToDateTime(HoraPadraoDoManual), fuso);
        }
        else if (DateOnly.TryParseExact(valor.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia))
        {
            utc = ParaUtc(dia.ToDateTime(HoraPadraoDoManual), fuso);
        }
        else if (DateTime.TryParse(valor, CultureInfo.InvariantCulture,
                     DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var instante))
        {
            utc = DateTime.SpecifyKind(instante, DateTimeKind.Utc);
        }
        else
        {
            return (default, "Data inválida. Use o formato 2026-12-20.");
        }

        // Tolerância de um dia: a tela manda só a data, e "hoje às 09:00" já passou às 10h.
        if (utc < DateTime.UtcNow.AddDays(-1))
            return (default, "Escolha uma data de hoje em diante.");

        return (utc, null);
    }

    private static DateTime ParaUtc(DateTime local, TimeZoneInfo fuso) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), fuso);

    private static DateTime Utc(DateOnly dia, TimeZoneInfo fuso) =>
        ParaUtc(dia.ToDateTime(TimeOnly.MinValue), fuso);

    private static DateOnly DiaLocal(DateTime utc, TimeZoneInfo fuso) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), fuso));

    private static async Task<TimeZoneInfo> FusoAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var id = await db.Tenants.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => t.Timezone)
            .FirstOrDefaultAsync(ct);
        return FusoHorario.Obter(id);
    }

    private static EnvioDeLembreteResposta Resposta(EnvioDeLembrete envio) => new(
        envio.Id,
        envio.Status,
        Rotulos.StatusDoLembrete(envio.Status),
        envio.AgendadaPara,
        envio.MotivoSupressao,
        envio.MotivoSupressao is { } motivo ? Rotulos.MotivoDeSupressao(motivo) : null,
        envio.Erro,
        envio.Code);

    /// <summary>Telefone completo só para quem tem a chave (a flag do mecânico já entra no <c>Pode</c>).</summary>
    private static bool TelefoneCompleto(HttpContext ctx) =>
        Permissoes.Pode(ctx, Permissoes.Clientes.TelefoneCompleto);

    /// <summary><see cref="LembreteErro"/> → resposta de API §0/§24 com o status HTTP certo.</summary>
    private static IResult Falha(LembreteErro erro) => erro.Code switch
    {
        CodigosDeLembrete.NaoEncontrado => Erros.NotFound(erro.Mensagem),
        CodigosDeLembrete.OperacaoInvalida => Erros.Conflict(erro.Mensagem, Erros.Codigos.OperacaoInvalida),
        CodigosDeLembrete.TelefoneInvalido => Erros.BadRequest(erro.Mensagem, Erros.Codigos.TelefoneInvalido),
        _ => Erros.BadRequest(erro.Mensagem, erro.Code),
    };
}
