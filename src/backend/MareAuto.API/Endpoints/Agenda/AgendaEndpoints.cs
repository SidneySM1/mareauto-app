using MareAuto.API.Common;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Schedule;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MareAuto.API.Endpoints.Agenda;

/// <summary>
/// Rotas da agenda (API §10): semana/dia por baia ou mecânico, slots livres, agendar (T02/T04),
/// remarcar, confirmar, "Chegou" (T07), não compareceu e cancelar (T08), mais os bloqueios.
///
/// Duas regras que valem em toda rota:
/// <list type="bullet">
/// <item><c>agenda.ver</c> é "próprio" para Mecânico e Auxiliar (REQUISITOS §3): eles veem só os
///   agendamentos em que são o mecânico — o recorte é no servidor, não na tela;</item>
/// <item>conflito de horário vira <c>avisos[]</c> num <c>200</c> para quem tem
///   <c>agenda.sobre_reservar</c> (ou já confirmou com <c>forcar=true</c>) e
///   <c>409 conflito_agenda</c> para os demais.</item>
/// </list>
/// </summary>
public sealed class AgendaEndpoints : IEndpointModule
{
    /// <summary>Teto de dias por consulta: a semana pede 7; dar folga para o mês sem virar varredura.</summary>
    private const int MaximoDeDias = 42;

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/agenda").WithTags("Agenda").RequireAuthorization();

        g.MapGet("", VerAgenda);
        g.MapGet("/opcoes", Opcoes);
        g.MapGet("/disponibilidade", Disponibilidade);

        g.MapGet("/bloqueios", ListarBloqueios);
        g.MapPost("/bloqueios", CriarBloqueio);
        g.MapPut("/bloqueios/{id:guid}", AtualizarBloqueio);
        g.MapDelete("/bloqueios/{id:guid}", ApagarBloqueio);

        g.MapGet("/{id:guid}", VerAgendamento);
        g.MapPost("", Criar);
        g.MapPut("/{id:guid}", Atualizar);
        g.MapPost("/{id:guid}/confirmar", Confirmar);
        g.MapPost("/{id:guid}/chegou", Chegou);
        g.MapPost("/{id:guid}/nao-compareceu", NaoCompareceu);
        g.MapPost("/{id:guid}/cancelar", Cancelar);
    }

    // ───────────────────────── Leitura ─────────────────────────

    /// <summary>
    /// <c>GET /api/agenda?de=2026-12-08&amp;ate=2026-12-14&amp;recurso=baia|mecanico&amp;baiaId=&amp;mecanicoId=</c>
    /// — os dias do período com horário, bloqueios e agendamentos, mais as baias e os mecânicos para
    /// as colunas. <c>recurso</c> não muda os dados, só documenta a intenção da tela.
    /// </summary>
    private static async Task<IResult> VerAgenda(
        HttpContext ctx, AppDbContext db, IAvailabilityService disponibilidade, IAgendaServiceOrderPort os,
        PrioridadeDaAgenda prioridades, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Agenda.Ver) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var hoje = DateOnly.FromDateTime(await AgoraLocalAsync(disponibilidade, tenantId, ct));
        var de = LerData(ctx.Request.Query["de"].FirstOrDefault()) ?? hoje;
        var ate = LerData(ctx.Request.Query["ate"].FirstOrDefault()) ?? de.AddDays(6);
        if (ate < de) (de, ate) = (ate, de);
        if (ate.DayNumber - de.DayNumber + 1 > MaximoDeDias)
            return Erros.BadRequest($"Peça no máximo {MaximoDeDias} dias de agenda por vez.");

        var query = db.Appointments.AsNoTracking().Where(a => a.Date >= de && a.Date <= ate);

        if (Guid.TryParse(ctx.Request.Query["baiaId"].FirstOrDefault(), out var baiaFiltro))
            query = query.Where(a => a.BayId == baiaFiltro);
        if (Guid.TryParse(ctx.Request.Query["mecanicoId"].FirstOrDefault(), out var mecanicoFiltro))
            query = query.Where(a => a.MechanicId == mecanicoFiltro);

        // "Mechanic (a própria)" de TELAS §3.12: quem tem a permissão no modo Próprio só vê os seus.
        if (SoOsProprios(ctx) && Usuario.UserId(ctx) is { } eu)
            query = query.Where(a => a.MechanicId == eu);

        var agendamentos = await query.OrderBy(a => a.Date).ThenBy(a => a.StartTime).ToListAsync(ct);

        // NIVEIS §1.4 — prioridade do nível ANTES da ordem de chegada, dentro da mesma faixa de
        // horário. Resolvida uma vez para o período inteiro (não por card) e só para quem disputa
        // faixa com outro — ver PrioridadeDaAgenda.
        var pesos = await prioridades.PorClienteAsync(tenantId, agendamentos, ct);

        var contexto = await CarregarContextoAsync(ctx, db, os, tenantId, agendamentos, ct);
        var horarios = await disponibilidade.HorariosAsync(tenantId, Usuario.BranchId(ctx), ct);
        var bloqueios = await disponibilidade.BloqueiosAsync(tenantId, de, ate, ct);
        var fuso = await disponibilidade.FusoAsync(tenantId, ct);

        var dias = new List<DiaDaAgendaResponse>();
        for (var data = de; data <= ate; data = data.AddDays(1))
        {
            var diaSemana = (int)data.DayOfWeek;
            horarios.TryGetValue(diaSemana, out var horario);
            dias.Add(new DiaDaAgendaResponse(
                data.ToString("yyyy-MM-dd"),
                diaSemana,
                MapearHorario(diaSemana, horario),
                bloqueios.Where(b => b.Data == data).Select(b => MapearBloqueio(b, contexto)).ToList(),
                PrioridadeDaAgenda.Ordenar(agendamentos.Where(a => a.Date == data), pesos)
                    .Select(a => Mapear(a, contexto, null, PrioridadeDaAgenda.Prioridade(a, pesos)))
                    .ToList()));
        }

        return Results.Ok(new AgendaResponse(
            de.ToString("yyyy-MM-dd"),
            ate.ToString("yyyy-MM-dd"),
            fuso.Id,
            dias,
            contexto.Baias.Values.OrderBy(b => b.Nome).ToList(),
            contexto.Mecanicos.Values.OrderBy(m => m.Nome).ToList()));
    }

    /// <summary><c>GET /api/agenda/{id}</c> — rota extra: o wizard de Nova entrada lê o agendamento por aqui.</summary>
    private static async Task<IResult> VerAgendamento(
        Guid id, HttpContext ctx, AppDbContext db, IAgendaServiceOrderPort os, IAppointmentService agenda, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Agenda.Ver) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        // Com rastreamento de propósito: o `rowVersion` (xmin) só existe para entidade rastreada,
        // e o PUT da agenda exige o mesmo valor (API §0).
        var agendamento = await db.Appointments.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (agendamento is null) return Erros.NotFound("Agendamento não encontrado.");

        if (SoOsProprios(ctx) && agendamento.MechanicId != Usuario.UserId(ctx))
            return Erros.Forbidden();

        var contexto = await CarregarContextoAsync(ctx, db, os, tenantId, [agendamento], ct);
        return Results.Ok(Mapear(agendamento, contexto, agenda.RowVersionDe(agendamento)));
    }

    /// <summary>
    /// <c>GET /api/agenda/opcoes</c> — baias, mecânicos, serviços com duração, os 7 horários e o que
    /// este usuário pode fazer. Rota extra a API §10 (anotada no relatório da integração): economiza
    /// três chamadas a outros módulos no slideout de agendamento.
    /// </summary>
    private static async Task<IResult> Opcoes(
        HttpContext ctx, AppDbContext db, IAvailabilityService disponibilidade, IAgendaServiceOrderPort os, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Agenda.Ver) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var baias = await db.Bays.AsNoTracking().Where(b => b.IsActive)
            .OrderBy(b => b.SortOrder).ThenBy(b => b.Name).ToListAsync(ct);

        var mecanicos = await db.AppUsers.AsNoTracking()
            .Where(u => u.IsActive && (u.Role == UserRole.Mechanic || u.Role == UserRole.MechanicAssistant
                        || (u.AtendeNoPatio && (u.Role == UserRole.Owner || u.Role == UserRole.Manager))))
            .OrderBy(u => u.Name).ToListAsync(ct);

        var servicos = await db.ServiceCatalogItems.AsNoTracking().Where(s => s.IsActive)
            .OrderByDescending(s => s.UsageCount).ThenBy(s => s.Name)
            .Select(s => new ServicoDaAgenda(s.Id, s.Name, s.StandardMinutes, s.Category))
            .Take(200).ToListAsync(ct);

        var horarios = await disponibilidade.HorariosAsync(tenantId, Usuario.BranchId(ctx), ct);
        var fuso = await disponibilidade.FusoAsync(tenantId, ct);

        return Results.Ok(new OpcoesDaAgendaResponse(
            baias.Select(MapearBaia).ToList(),
            mecanicos.Select(MapearUsuario).ToList(),
            servicos,
            Enumerable.Range(0, 7).Select(d => MapearHorario(d, horarios.GetValueOrDefault(d))).ToList(),
            AvailabilityService.PassoEmMinutos,
            AvailabilityService.DuracaoPadraoEmMinutos,
            Permissoes.Pode(ctx, Permissoes.Agenda.SobreReservar),
            Permissoes.Pode(ctx, Permissoes.Agenda.Editar),
            Permissoes.Pode(ctx, Permissoes.Os.Criar),
            os.Disponivel,
            fuso.Id));
    }

    /// <summary><c>GET /api/agenda/disponibilidade?data=&amp;minutos=&amp;baiaId=&amp;mecanicoId=</c> — a grade de 30 min do dia.</summary>
    private static async Task<IResult> Disponibilidade(
        HttpContext ctx, IAvailabilityService disponibilidade, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Agenda.Ver) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var data = LerData(ctx.Request.Query["data"].FirstOrDefault());
        if (data is null)
            return Erros.Validacao(new Dictionary<string, string> { ["data"] = "Informe a data no formato AAAA-MM-DD." });

        var minutos = int.TryParse(ctx.Request.Query["minutos"].FirstOrDefault(), out var m) && m > 0
            ? m
            : AvailabilityService.DuracaoPadraoEmMinutos;

        Guid? baiaId = Guid.TryParse(ctx.Request.Query["baiaId"].FirstOrDefault(), out var b) ? b : null;
        Guid? mecanicoId = Guid.TryParse(ctx.Request.Query["mecanicoId"].FirstOrDefault(), out var k) ? k : null;

        var slots = await disponibilidade.SlotsAsync(tenantId, data.Value, minutos, baiaId, mecanicoId, ct);
        var horarios = await disponibilidade.HorariosAsync(tenantId, Usuario.BranchId(ctx), ct);
        var diaSemana = (int)data.Value.DayOfWeek;

        return Results.Ok(new DisponibilidadeResponse(
            data.Value.ToString("yyyy-MM-dd"),
            minutos,
            MapearHorario(diaSemana, horarios.GetValueOrDefault(diaSemana)),
            slots.Select(s => new SlotResponse(Hora(s.Inicio), Hora(s.Fim), s.Livre, s.Motivo)).ToList()));
    }

    // ───────────────────────── Agendar e mover ─────────────────────────

    /// <summary>
    /// <c>POST /api/agenda</c> — agenda (API §10). Com <c>osId</c> vincula a OS em Contato e aplica
    /// T04 sem criar outra; sem <c>osId</c> e com cliente+veículo cria a OS <c>Scheduled</c> (T02);
    /// só com nome e telefone, nenhuma OS nasce até alguém dar entrada.
    /// </summary>
    private static async Task<IResult> Criar(
        NovoAgendamentoRequest req, HttpContext ctx, AppDbContext db, IAppointmentService agenda,
        IAgendaServiceOrderPort os, IUnitOfWork uow, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Agenda.Editar) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var campos = new Dictionary<string, string>();
        var data = LerData(req.Data);
        if (data is null) campos["data"] = "Informe a data no formato AAAA-MM-DD.";
        var inicio = LerHora(req.Inicio);
        if (inicio is null) campos["inicio"] = "Informe a hora no formato HH:MM.";
        if (campos.Count > 0) return Erros.Validacao(campos);

        if (!LerEnum<AppointmentSource>(req.Origem, out var origem)) origem = AppointmentSource.Phone;

        var resultado = await agenda.CriarAsync(new NovoAgendamento(
            tenantId,
            data!.Value,
            inicio!.Value,
            req.Minutos ?? 0,
            req.OsId,
            req.ClienteId,
            req.VeiculoId,
            req.ContatoNome,
            req.ContatoTelefone,
            req.ServicoIds,
            req.BaiaId,
            req.MecanicoId,
            req.FilialId ?? Usuario.BranchId(ctx),
            req.Motivo,
            origem,
            req.Observacao,
            req.EnviarConfirmacao,
            req.Forcar,
            Permissoes.Pode(ctx, Permissoes.Agenda.SobreReservar)),
            Usuario.UserId(ctx), ct);

        if (!resultado.Ok) return Traduzir(resultado);

        await uow.CommitAsync(ct);
        return Results.Ok(await MontarAcaoAsync(ctx, db, os, tenantId, resultado, agenda, ct));
    }

    /// <summary><c>PUT /api/agenda/{id}</c> — reagendar/editar (<c>appointment.rescheduled_or_cancelled</c>).</summary>
    private static async Task<IResult> Atualizar(
        Guid id, EditarAgendamentoRequest req, HttpContext ctx, AppDbContext db, IAppointmentService agenda,
        IAgendaServiceOrderPort os, IUnitOfWork uow, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Agenda.Editar) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var campos = new Dictionary<string, string>();
        DateOnly? data = null;
        if (req.Data is not null)
        {
            data = LerData(req.Data);
            if (data is null) campos["data"] = "Informe a data no formato AAAA-MM-DD.";
        }
        TimeOnly? inicio = null;
        if (req.Inicio is not null)
        {
            inicio = LerHora(req.Inicio);
            if (inicio is null) campos["inicio"] = "Informe a hora no formato HH:MM.";
        }
        if (campos.Count > 0) return Erros.Validacao(campos);

        var resultado = await agenda.AtualizarAsync(tenantId, id, new EdicaoDeAgendamento(
            data, inicio, req.Minutos, req.BaiaId, req.LimparBaia, req.MecanicoId, req.LimparMecanico,
            req.ServicoIds, req.Motivo, req.Observacao, req.RowVersion, req.Forcar,
            Permissoes.Pode(ctx, Permissoes.Agenda.SobreReservar)),
            Usuario.UserId(ctx), ct);

        if (!resultado.Ok) return Traduzir(resultado);

        await uow.CommitAsync(ct);
        return Results.Ok(await MontarAcaoAsync(ctx, db, os, tenantId, resultado, agenda, ct));
    }

    /// <summary><c>POST /api/agenda/{id}/confirmar</c> — <c>Confirmed</c> (<c>appointment.confirmed</c>).</summary>
    private static Task<IResult> Confirmar(
        Guid id, HttpContext ctx, AppDbContext db, IAppointmentService agenda, IAgendaServiceOrderPort os,
        IUnitOfWork uow, CancellationToken ct) =>
        AcaoAsync(ctx, db, agenda, os, uow, Permissoes.Agenda.Editar,
            (tenantId, actor) => agenda.ConfirmarAsync(tenantId, id, actor, ct), ct);

    /// <summary>
    /// <c>POST /api/agenda/{id}/chegou</c> — permissão <c>os.criar</c> (API §10): com OS aplica T07;
    /// sem OS devolve <c>wizardUrl</c> para a Nova entrada já pré-preenchida.
    /// </summary>
    private static Task<IResult> Chegou(
        Guid id, HttpContext ctx, AppDbContext db, IAppointmentService agenda, IAgendaServiceOrderPort os,
        IUnitOfWork uow, CancellationToken ct) =>
        AcaoAsync(ctx, db, agenda, os, uow, Permissoes.Os.Criar,
            (tenantId, actor) => agenda.ChegouAsync(tenantId, id, actor, ct), ct);

    /// <summary><c>POST /api/agenda/{id}/nao-compareceu</c> — <c>NoShow</c> + T08 (<c>appointment.no_show</c>).</summary>
    private static Task<IResult> NaoCompareceu(
        Guid id, HttpContext ctx, AppDbContext db, IAppointmentService agenda, IAgendaServiceOrderPort os,
        IUnitOfWork uow, CancellationToken ct) =>
        AcaoAsync(ctx, db, agenda, os, uow, Permissoes.Agenda.Editar,
            (tenantId, actor) => agenda.NaoCompareceuAsync(tenantId, id, actor, ct), ct);

    /// <summary><c>POST /api/agenda/{id}/cancelar</c> — <c>{motivo}</c> → T08.</summary>
    private static Task<IResult> Cancelar(
        Guid id, CancelarAgendamentoRequest? req, HttpContext ctx, AppDbContext db, IAppointmentService agenda,
        IAgendaServiceOrderPort os, IUnitOfWork uow, CancellationToken ct) =>
        AcaoAsync(ctx, db, agenda, os, uow, Permissoes.Agenda.Editar,
            (tenantId, actor) => agenda.CancelarAsync(tenantId, id, req?.Motivo, actor, ct), ct);

    /// <summary>Mesmo esqueleto das quatro ações: permissão → serviço → commit → resposta.</summary>
    private static async Task<IResult> AcaoAsync(
        HttpContext ctx, AppDbContext db, IAppointmentService agenda, IAgendaServiceOrderPort os, IUnitOfWork uow,
        string permissao, Func<Guid, Guid?, Task<ResultadoDaAgenda>> acao, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, permissao) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var resultado = await acao(tenantId, Usuario.UserId(ctx));
        if (!resultado.Ok) return Traduzir(resultado);

        await uow.CommitAsync(ct);
        return Results.Ok(await MontarAcaoAsync(ctx, db, os, tenantId, resultado, agenda, ct));
    }

    // ───────────────────────── Bloqueios ─────────────────────────

    /// <summary><c>GET /api/agenda/bloqueios?de=&amp;ate=</c> — com os recorrentes já expandidos.</summary>
    private static async Task<IResult> ListarBloqueios(
        HttpContext ctx, AppDbContext db, IAvailabilityService disponibilidade, IAgendaServiceOrderPort os, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Agenda.Ver) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var hoje = DateOnly.FromDateTime(await AgoraLocalAsync(disponibilidade, tenantId, ct));
        var de = LerData(ctx.Request.Query["de"].FirstOrDefault()) ?? hoje;
        var ate = LerData(ctx.Request.Query["ate"].FirstOrDefault()) ?? de.AddDays(30);
        if (ate < de) (de, ate) = (ate, de);
        if (ate.DayNumber - de.DayNumber + 1 > 366)
            return Erros.BadRequest("Peça no máximo um ano de bloqueios por vez.");

        var bloqueios = await disponibilidade.BloqueiosAsync(tenantId, de, ate, ct);
        var contexto = await CarregarContextoAsync(ctx, db, os, tenantId, [], ct);
        var regras = await db.ScheduleBlocks.AsNoTracking()
            .Where(b => b.RecurrenceRule != null)
            .ToDictionaryAsync(b => b.Id, b => b.RecurrenceRule, ct);

        return Results.Ok(bloqueios
            .Select(b => MapearBloqueio(b, contexto, regras.GetValueOrDefault(b.Id)))
            .ToList());
    }

    /// <summary><c>POST /api/agenda/bloqueios</c> — <c>{baiaId?, mecanicoId?, inicio, fim, motivo, rrule?}</c>.</summary>
    private static async Task<IResult> CriarBloqueio(
        BloqueioRequest req, HttpContext ctx, AppDbContext db, IAvailabilityService disponibilidade,
        IActivityLogger log, IUnitOfWork uow, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Agenda.Editar) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var fuso = await disponibilidade.FusoAsync(tenantId, ct);
        if (ValidarBloqueio(req, fuso, out var inicio, out var fim, out var motivo) is { } invalido) return invalido;
        if (await RecursoDoBloqueioInvalidoAsync(db, req, ct) is { } erroRecurso) return erroRecurso;

        var bloqueio = new ScheduleBlock
        {
            TenantId = tenantId,
            BayId = req.BaiaId,
            MechanicId = req.MecanicoId,
            BranchId = req.FilialId ?? Usuario.BranchId(ctx),
            StartAt = inicio,
            EndAt = fim,
            Reason = motivo,
            RecurrenceRule = NormalizarRrule(req.Rrule),
        };
        db.ScheduleBlocks.Add(bloqueio);

        log.Log(nameof(ScheduleBlock), bloqueio.Id, "agenda.bloqueio.criado", new
        {
            inicio = bloqueio.StartAt,
            fim = bloqueio.EndAt,
            motivo = bloqueio.Reason,
            baiaId = bloqueio.BayId,
            mecanicoId = bloqueio.MechanicId,
            rrule = bloqueio.RecurrenceRule,
        });
        await uow.CommitAsync(ct);

        return Results.Ok(await MapearBloqueioSalvoAsync(db, disponibilidade, tenantId, bloqueio, ct));
    }

    /// <summary><c>PUT /api/agenda/bloqueios/{id}</c>.</summary>
    private static async Task<IResult> AtualizarBloqueio(
        Guid id, BloqueioRequest req, HttpContext ctx, AppDbContext db, IAvailabilityService disponibilidade,
        IActivityLogger log, IUnitOfWork uow, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Agenda.Editar) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var bloqueio = await db.ScheduleBlocks.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (bloqueio is null) return Erros.NotFound("Bloqueio não encontrado.");

        var fuso = await disponibilidade.FusoAsync(tenantId, ct);
        if (ValidarBloqueio(req, fuso, out var inicio, out var fim, out var motivo) is { } invalido) return invalido;
        if (await RecursoDoBloqueioInvalidoAsync(db, req, ct) is { } erroRecurso) return erroRecurso;

        var antes = new { bloqueio.StartAt, bloqueio.EndAt, bloqueio.Reason, bloqueio.BayId, bloqueio.MechanicId, bloqueio.RecurrenceRule };

        bloqueio.BayId = req.BaiaId;
        bloqueio.MechanicId = req.MecanicoId;
        bloqueio.StartAt = inicio;
        bloqueio.EndAt = fim;
        bloqueio.Reason = motivo;
        bloqueio.RecurrenceRule = NormalizarRrule(req.Rrule);

        log.Log(nameof(ScheduleBlock), bloqueio.Id, "agenda.bloqueio.editado", new
        {
            antes,
            depois = new { bloqueio.StartAt, bloqueio.EndAt, bloqueio.Reason, bloqueio.BayId, bloqueio.MechanicId, bloqueio.RecurrenceRule },
        });
        await uow.CommitAsync(ct);

        return Results.Ok(await MapearBloqueioSalvoAsync(db, disponibilidade, tenantId, bloqueio, ct));
    }

    /// <summary><c>DELETE /api/agenda/bloqueios/{id}</c>.</summary>
    private static async Task<IResult> ApagarBloqueio(
        Guid id, HttpContext ctx, AppDbContext db, IActivityLogger log, IUnitOfWork uow, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Agenda.Editar) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out _)) return Erros.Unauthorized();

        var bloqueio = await db.ScheduleBlocks.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (bloqueio is null) return Erros.NotFound("Bloqueio não encontrado.");

        db.ScheduleBlocks.Remove(bloqueio);
        log.Log(nameof(ScheduleBlock), bloqueio.Id, "agenda.bloqueio.apagado", new
        {
            inicio = bloqueio.StartAt,
            fim = bloqueio.EndAt,
            motivo = bloqueio.Reason,
            rrule = bloqueio.RecurrenceRule,
        });
        await uow.CommitAsync(ct);

        return Results.NoContent();
    }

    private static IResult? ValidarBloqueio(
        BloqueioRequest req, TimeZoneInfo fuso, out DateTime inicio, out DateTime fim, out string motivo)
    {
        inicio = default;
        fim = default;
        motivo = string.Empty;

        var campos = new Dictionary<string, string>();

        var i = LerInstante(req.Inicio, fuso);
        if (i is null) campos["inicio"] = "Informe o início do bloqueio (data e hora).";
        var f = LerInstante(req.Fim, fuso);
        if (f is null) campos["fim"] = "Informe o fim do bloqueio (data e hora).";
        if (i is not null && f is not null && f <= i) campos["fim"] = "O fim deve ser depois do início.";

        var texto = req.Motivo?.Trim();
        if (string.IsNullOrWhiteSpace(texto)) campos["motivo"] = "Diga o motivo do bloqueio (ex.: rampa em manutenção).";
        else if (texto.Length > 120) campos["motivo"] = "O motivo deve ter até 120 caracteres.";

        if (!RecurrenceParser.Valida(req.Rrule, out var erroRrule) && erroRrule is not null)
            campos["rrule"] = erroRrule;

        if (req.BaiaId is not null && req.MecanicoId is not null)
            campos["baiaId"] = "Escolha bloquear a baia OU o mecânico (deixe os dois em branco para a oficina toda).";

        if (campos.Count > 0) return Erros.Validacao(campos);

        inicio = i!.Value;
        fim = f!.Value;
        motivo = texto!;
        return null;
    }

    private static async Task<IResult?> RecursoDoBloqueioInvalidoAsync(AppDbContext db, BloqueioRequest req, CancellationToken ct)
    {
        if (req.BaiaId is { } b && !await db.Bays.AsNoTracking().AnyAsync(x => x.Id == b, ct))
            return Erros.Validacao(new Dictionary<string, string> { ["baiaId"] = "Baia não encontrada." });
        if (req.MecanicoId is { } m && !await db.AppUsers.AsNoTracking().AnyAsync(x => x.Id == m, ct))
            return Erros.Validacao(new Dictionary<string, string> { ["mecanicoId"] = "Mecânico não encontrado." });
        return null;
    }

    private static string? NormalizarRrule(string? rrule)
    {
        var regra = RecurrenceParser.Analisar(rrule, out var erro);
        return erro is null ? regra?.Normalizada() : null;
    }

    private static async Task<BloqueioResponse> MapearBloqueioSalvoAsync(
        AppDbContext db, IAvailabilityService disponibilidade, Guid tenantId, ScheduleBlock bloqueio, CancellationToken ct)
    {
        var fuso = await disponibilidade.FusoAsync(tenantId, ct);
        var inicioLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(bloqueio.StartAt, DateTimeKind.Utc), fuso);
        var fimLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(bloqueio.EndAt, DateTimeKind.Utc), fuso);

        var baia = bloqueio.BayId is { } b
            ? await db.Bays.AsNoTracking().Where(x => x.Id == b).Select(x => x.Name).FirstOrDefaultAsync(ct)
            : null;
        var mecanico = bloqueio.MechanicId is { } m
            ? await db.AppUsers.AsNoTracking().Where(x => x.Id == m).Select(x => x.Name).FirstOrDefaultAsync(ct)
            : null;

        return new BloqueioResponse(
            bloqueio.Id,
            inicioLocal.ToString("yyyy-MM-dd"),
            inicioLocal.ToString("HH:mm"),
            fimLocal.ToString("HH:mm"),
            bloqueio.Reason,
            bloqueio.BayId, baia, bloqueio.MechanicId, mecanico,
            bloqueio.OficinaToda, bloqueio.RecurrenceRule is not null, bloqueio.RecurrenceRule);
    }

    // ───────────────────────── Contexto e mapeamento ─────────────────────────

    /// <summary>
    /// Nomes de cliente, veículo, baia e mecânico, mais as OS vinculadas, num pedido só por tabela —
    /// é o que impede a agenda de virar N+1 ao desenhar uma semana cheia.
    /// </summary>
    private sealed record ContextoDaAgenda(
        Dictionary<Guid, Customer> Clientes,
        Dictionary<Guid, Vehicle> Veiculos,
        Dictionary<Guid, RecursoResumo> Baias,
        Dictionary<Guid, RecursoResumo> Mecanicos,
        Dictionary<Guid, string> Servicos,
        IReadOnlyDictionary<Guid, AgendaOsResumo> Os,
        bool TelefoneCompleto,
        // Quem assina a URL da foto do carro (VEI-09). Viaja no contexto porque o mapeador do
        // agendamento é estático e não alcança o DI — e sem assinatura a foto volta 404 no `<img>`.
        IFileStorage Storage);

    private static async Task<ContextoDaAgenda> CarregarContextoAsync(
        HttpContext ctx, AppDbContext db, IAgendaServiceOrderPort os, Guid tenantId,
        IReadOnlyList<Appointment> agendamentos, CancellationToken ct)
    {
        var clienteIds = agendamentos.Where(a => a.CustomerId is not null).Select(a => a.CustomerId!.Value).Distinct().ToList();
        var veiculoIds = agendamentos.Where(a => a.VehicleId is not null).Select(a => a.VehicleId!.Value).Distinct().ToList();
        var osIds = agendamentos.Where(a => a.ServiceOrderId is not null).Select(a => a.ServiceOrderId!.Value).Distinct().ToList();

        var servicoIds = agendamentos.SelectMany(a => a.ServiceCatalogItemIds).Distinct().ToList();

        Dictionary<Guid, Customer> clientes = clienteIds.Count == 0
            ? new()
            : await db.Customers.AsNoTracking().Where(c => clienteIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);

        Dictionary<Guid, Vehicle> veiculos = veiculoIds.Count == 0
            ? new()
            : await db.Vehicles.AsNoTracking().Where(v => veiculoIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, ct);

        Dictionary<Guid, string> servicos = servicoIds.Count == 0
            ? new()
            : await db.ServiceCatalogItems.AsNoTracking().Where(s => servicoIds.Contains(s.Id))
                .ToDictionaryAsync(s => s.Id, s => s.Name, ct);

        var baias = await db.Bays.AsNoTracking()
            .OrderBy(b => b.SortOrder).ThenBy(b => b.Name)
            .ToDictionaryAsync(b => b.Id, MapearBaia, ct);

        var mecanicos = await db.AppUsers.AsNoTracking()
            .Where(u => u.Role == UserRole.Mechanic || u.Role == UserRole.MechanicAssistant
                     || (u.AtendeNoPatio && (u.Role == UserRole.Owner || u.Role == UserRole.Manager)))
            .OrderBy(u => u.Name)
            .ToDictionaryAsync(u => u.Id, MapearUsuario, ct);

        var resumos = osIds.Count == 0
            ? new Dictionary<Guid, AgendaOsResumo>()
            : await os.ResumosAsync(tenantId, osIds, ct);

        return new ContextoDaAgenda(clientes, veiculos, baias, mecanicos, servicos, resumos,
            Permissoes.Pode(ctx, Permissoes.Clientes.TelefoneCompleto),
            ctx.RequestServices.GetRequiredService<IFileStorage>());
    }

    private static AgendamentoResponse Mapear(Appointment a, ContextoDaAgenda ctx, uint? rowVersion,
        int prioridadeNivel = 0)
    {
        Customer? cliente = a.CustomerId is { } cid && ctx.Clientes.TryGetValue(cid, out var c) ? c : null;
        Vehicle? veiculo = a.VehicleId is { } vid && ctx.Veiculos.TryGetValue(vid, out var v) ? v : null;
        AgendaOsResumo? os = a.ServiceOrderId is { } oid && ctx.Os.TryGetValue(oid, out var o) ? o : null;

        var telefone = cliente?.Phone ?? a.ContactPhone;
        var temWhatsApp = cliente?.PhoneIsWhatsApp ?? true;

        // "Dar entrada" aparece enquanto o cliente não chegou; com OS, só quando ela está em Scheduled.
        var podeDarEntrada = a.Status is AppointmentStatus.Scheduled or AppointmentStatus.Confirmed
                             && (os is null || os.PodeDarEntrada);

        return new AgendamentoResponse(
            a.Id,
            a.Date.ToString("yyyy-MM-dd"),
            Hora(a.StartTime),
            Hora(a.EndTime),
            a.EstimatedMinutes,
            a.Status.ToString(),
            Rotulos.StatusDoAgendamento(a.Status),
            new ClienteDoAgendamento(
                cliente?.Id,
                a.NomeExibicao(cliente?.Name),
                ctx.TelefoneCompleto ? telefone : null,
                Telefone.Mascarar(telefone),
                temWhatsApp,
                cliente is not null),
            veiculo is null ? null : new VeiculoDoAgendamento(
                veiculo.Id,
                veiculo.Plate,
                Placa.Formatar(veiculo.Plate),
                veiculo.PlateFormat.ToString(),
                veiculo.Brand,
                veiculo.ModelFamily,
                veiculo.ModelYear,
                ImagemDoCarro.Url(ctx.Storage, veiculo) ?? UrlDaPrevia(veiculo),
                $"/api/vehicles/brands/{Uri.EscapeDataString(veiculo.Brand)}/logo"),
            a.ServiceCatalogItemIds
                .Select(id => new RecursoResumo(id, ctx.Servicos.GetValueOrDefault(id, "Serviço")))
                .ToList(),
            a.MechanicId is { } mid && ctx.Mecanicos.TryGetValue(mid, out var mec) ? mec : null,
            a.BayId is { } bid && ctx.Baias.TryGetValue(bid, out var baia) ? baia : null,
            a.ServiceOrderId,
            os?.Numero,
            os is null ? null : os.Status.ToString(),
            podeDarEntrada,
            a.Reason,
            a.Source.ToString(),
            Rotulos.OrigemDoAgendamento(a.Source),
            a.Notes,
            a.ConfirmedAt?.ToString("O"),
            a.ArrivedAt?.ToString("O"),
            a.CancelReason,
            rowVersion,
            a.PedidoPublico,
            VeiculoInformado(a),
            prioridadeNivel);
    }

    /// <summary>
    /// O veículo como quem agendou pelo link o descreveu: "Carro · Honda Civic 2008 · ABC-1D23".
    /// <c>null</c> quando há veículo cadastrado (aí vale a ficha) ou quando nada foi informado.
    /// </summary>
    private static string? VeiculoInformado(Appointment a)
    {
        if (a.VehicleId is not null) return null;

        var partes = new[]
        {
            a.ContactVehicleCategory is { } c ? Rotulos.Categoria(c) : null,
            a.ContactVehicleDescription,
            Placa.Formatar(a.ContactVehiclePlate) is { Length: > 0 } p ? p : null,
        };
        var texto = string.Join(" · ", partes.Where(x => !string.IsNullOrWhiteSpace(x)));
        return texto.Length == 0 ? null : texto;
    }

    /// <summary>Monta a resposta das ações, relendo cliente/veículo/OS do agendamento salvo.</summary>
    private static async Task<AcaoDaAgendaResponse> MontarAcaoAsync(
        HttpContext ctx, AppDbContext db, IAgendaServiceOrderPort os, Guid tenantId,
        ResultadoDaAgenda resultado, IAppointmentService agenda, CancellationToken ct)
    {
        var agendamento = resultado.Agendamento!;
        var contexto = await CarregarContextoAsync(ctx, db, os, tenantId, [agendamento], ct);
        var rowVersion = agenda.RowVersionDe(agendamento);

        return new AcaoDaAgendaResponse(
            Mapear(agendamento, contexto, rowVersion),
            resultado.Avisos,
            resultado.OsId,
            resultado.OsNumero,
            resultado.WizardUrl);
    }

    /// <summary>Erro do serviço → HTTP de API §24, com os extras que o front usa.</summary>
    private static IResult Traduzir(ResultadoDaAgenda r)
    {
        if (r.Campos.Count > 0) return Erros.Validacao(r.Campos, r.Erro);

        // 409 os_aberta_para_veiculo leva a OS no corpo: o front oferece "Agendar nesta OS".
        if (r.Codigo == CodigosDaAgenda.OsAbertaParaVeiculo)
            return Results.Json(new { error = r.Erro, code = r.Codigo, osId = r.OsId, osNumero = r.OsNumero },
                statusCode: StatusCodes.Status409Conflict);

        // 409 conflito_agenda leva os avisos: a tela mostra o amarelo e oferece "Agendar mesmo assim".
        if (r.Codigo == CodigosDaAgenda.ConflitoAgenda)
            return Results.Json(new { error = r.Erro, code = r.Codigo, avisos = r.Avisos },
                statusCode: StatusCodes.Status409Conflict);

        return Results.Json(new { error = r.Erro, code = r.Codigo }, statusCode: r.Status);
    }

    private static RecursoResumo MapearBaia(Bay b) =>
        new(b.Id, b.Name, null, b.Type.ToString(), Rotulos.TipoDeBaia(b.Type));

    private static RecursoResumo MapearUsuario(AppUser u) =>
        new(u.Id, u.Name, u.CalendarColor, u.Role.ToString(), Rotulos.Papel(u.Role));

    private static BloqueioResponse MapearBloqueio(BloqueioDoDia b, ContextoDaAgenda ctx, string? rrule = null) =>
        new(b.Id,
            b.Data.ToString("yyyy-MM-dd"),
            Hora(b.Inicio),
            Hora(b.Fim),
            b.Motivo,
            b.BaiaId,
            b.BaiaId is { } bid && ctx.Baias.TryGetValue(bid, out var baia) ? baia.Nome : null,
            b.MecanicoId,
            b.MecanicoId is { } mid && ctx.Mecanicos.TryGetValue(mid, out var mec) ? mec.Nome : null,
            b.OficinaToda,
            b.Recorrente,
            rrule);

    private static HorarioDoDiaResponse MapearHorario(int diaSemana, WorkingHours? h) =>
        new(diaSemana,
            Rotulos.DiaDaSemana(diaSemana),
            h?.OpensAt is { } abre ? Hora(abre) : null,
            h?.ClosesAt is { } fecha ? Hora(fecha) : null,
            h?.BreakStart is { } ai ? Hora(ai) : null,
            h?.BreakEnd is { } af ? Hora(af) : null,
            h is null || h.IsClosed);

    /// <summary>Prévia do modelo pela rota anônima do módulo <c>veiculos</c> (CONTEXTO §4.6).</summary>
    private static string UrlDaPrevia(Vehicle v) =>
        $"/api/vehicles/preview/imagem?brand={Uri.EscapeDataString(v.Brand)}&model={Uri.EscapeDataString(v.ModelFamily)}" +
        (v.ModelYear is { } ano ? $"&year={ano}" : string.Empty);

    // ───────────────────────── Leitura de parâmetros ─────────────────────────

    private static string Hora(TimeOnly h) => h.ToString("HH\\:mm");

    private static DateOnly? LerData(string? valor) =>
        DateOnly.TryParseExact(valor, "yyyy-MM-dd", out var d) ? d : null;

    private static TimeOnly? LerHora(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        if (TimeOnly.TryParseExact(valor, "HH\\:mm", out var h)) return h;
        if (TimeOnly.TryParseExact(valor, "HH\\:mm\\:ss", out h)) return h;
        return null;
    }

    /// <summary>
    /// Instante do bloqueio: aceita ISO com fuso (<c>2026-12-08T11:00:00Z</c>) e também
    /// <c>2026-12-08T08:00</c> / <c>2026-12-08 08:00</c>, que são hora LOCAL da oficina — é o que o
    /// front manda quando a pessoa escolhe no seletor.
    /// </summary>
    private static DateTime? LerInstante(string? valor, TimeZoneInfo fuso)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;

        var temFuso = valor.EndsWith("Z", StringComparison.OrdinalIgnoreCase)
                      || valor.Contains('+')
                      || (valor.Length > 10 && valor[10..].Contains('-'));
        if (temFuso && DateTimeOffset.TryParse(valor, null, System.Globalization.DateTimeStyles.None, out var comFuso))
            return comFuso.UtcDateTime;

        if (DateTime.TryParse(valor, null, System.Globalization.DateTimeStyles.None, out var local))
            return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), fuso);

        return null;
    }

    private static bool LerEnum<TEnum>(string? valor, out TEnum resultado) where TEnum : struct, Enum =>
        Enum.TryParse(valor, ignoreCase: true, out resultado);

    /// <summary>Mecânico e Auxiliar têm <c>agenda.ver</c> no modo Próprio (REQUISITOS §3).</summary>
    private static bool SoOsProprios(HttpContext ctx) =>
        Permissoes.ModoDe(Usuario.Role(ctx), Permissoes.Agenda.Ver) == Permissoes.Modo.Proprio;

    private static async Task<DateTime> AgoraLocalAsync(IAvailabilityService disponibilidade, Guid tenantId, CancellationToken ct)
    {
        var fuso = await disponibilidade.FusoAsync(tenantId, ct);
        return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, fuso);
    }
}
