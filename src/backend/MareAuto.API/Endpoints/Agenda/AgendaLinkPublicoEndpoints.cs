using MareAuto.API.Common;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Schedule;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Agenda;

/// <summary>
/// Configuração do link público de agendamento (AGE-06) — <c>/api/agenda/link-publico</c>.
///
/// Mora no módulo <c>agenda</c> (a entidade e as regras são daqui) mas a TELA é a seção
/// "Link de agendamento" das Configurações: quem mexe é Dono ou Gerente, então a permissão é
/// <c>configuracoes.editar</c> e não <c>agenda.editar</c> — uma recepcionista marca horário, não
/// decide o que a oficina publica no Instagram.
///
/// A resposta leva, além da configuração, o que a tela precisa para EXPLICAR cada escolha: a lista
/// de serviços do catálogo, os papéis com gente ativa, quantas baias existem e se o grupo do
/// WhatsApp está configurado em Integrações. Sem isso o dono marca "avisar no grupo" e nada chega,
/// sem nenhuma pista do motivo.
/// </summary>
public sealed class AgendaLinkPublicoEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/agenda/link-publico").WithTags("Agenda").RequireAuthorization();

        g.MapGet("", Ver);
        g.MapPut("", Salvar);
        g.MapPost("/novo-link", NovoLink);
    }

    private static async Task<IResult> Ver(
        HttpContext ctx, AppDbContext db, IPublicBookingSettingsService servico, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Configuracoes.Editar) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var config = await servico.ObterAsync(tenantId, rastrear: false, ct);
        return Results.Ok(await MontarAsync(db, servico, tenantId, config, ct));
    }

    private static async Task<IResult> Salvar(
        LinkPublicoRequest req, HttpContext ctx, AppDbContext db, IPublicBookingSettingsService servico,
        IUnitOfWork uow, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Configuracoes.Editar) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var resultado = await servico.SalvarAsync(tenantId, new EdicaoDoLinkPublico(
            req.Ligado,
            req.ServicoIds,
            req.CategoriasDeVeiculo,
            req.AntecedenciaMinimaHoras,
            req.JanelaMaximaDias,
            req.MinutosPorEncaixe,
            req.PorFaixaDeHorario,
            req.ConfirmacaoAutomatica,
            req.AvisarGrupo,
            req.AvisarNumero,
            req.LimparAvisarNumero,
            req.AvisarPapeis,
            req.ExigirPlaca,
            req.MaximoEmAbertoPorTelefone,
            req.MaximoPorIpPorDia,
            req.Recado), ct);

        if (!resultado.Ok)
            return resultado.Campos.Count > 0
                ? Erros.Validacao(resultado.Campos, resultado.Erro)
                : Results.Json(new { error = resultado.Erro, code = resultado.Codigo }, statusCode: resultado.Status);

        await uow.CommitAsync(ct);
        return Results.Ok(await MontarAsync(db, servico, tenantId, resultado.Config!, ct));
    }

    /// <summary><c>POST /api/agenda/link-publico/novo-link</c> — o link antigo para de funcionar na hora.</summary>
    private static async Task<IResult> NovoLink(
        HttpContext ctx, AppDbContext db, IPublicBookingSettingsService servico, IUnitOfWork uow, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Configuracoes.Editar) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var config = await servico.RotacionarAsync(tenantId, ct);
        await uow.CommitAsync(ct);

        return Results.Ok(await MontarAsync(db, servico, tenantId, config, ct));
    }

    // ───────────────────────── Resposta ─────────────────────────

    private static async Task<LinkPublicoResponse> MontarAsync(
        AppDbContext db, IPublicBookingSettingsService servico, Guid tenantId, PublicBookingSettings config,
        CancellationToken ct)
    {
        var catalogo = await db.ServiceCatalogItems.AsNoTracking()
            .Where(s => s.IsActive)
            .OrderByDescending(s => s.UsageCount).ThenBy(s => s.Name)
            .Select(s => new ServicoDoCatalogoParaLink(s.Id, s.Name, s.Category, s.StandardMinutes))
            .Take(200)
            .ToListAsync(ct);

        // Papéis com gente ativa: oferecer "Estoquista" numa oficina sem estoquista é pedir para o
        // aviso cair no vazio (é o que `FallbackRoles` conserta no despachante, mas a tela deve ser honesta).
        var papeisComGente = await db.AppUsers.AsNoTracking()
            .Where(u => u.IsActive)
            .Select(u => u.Role)
            .Distinct()
            .ToListAsync(ct);

        var baiasAtivas = await db.Bays.AsNoTracking().CountAsync(b => b.IsActive, ct);

        // Unidades ativas, só com o módulo `filiais` ligado: com uma unidade (o caso de todo mundo
        // hoje) o número não interessa e a tela não avisa nada. Com duas, o link serve só a
        // principal, e a oficina precisa saber ANTES de divulgar.
        var settings = await db.TenantSettings.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
        var unidadesAtivas = settings?.MultiBranchEnabled == true
            ? await db.Branches.AsNoTracking().CountAsync(b => b.IsActive, ct)
            : 1;
        var grupo = await servico.GrupoDaOficinaAsync(tenantId, ct);

        return new LinkPublicoResponse(
            config.Enabled,
            servico.Link(config),
            config.PublicTokenVersion,
            [.. config.AllowedServiceIds],
            [.. config.AllowedVehicleCategories],
            config.MinLeadHours,
            config.MaxLeadDays,
            config.SlotDurationMinutes,
            config.SlotCapacity,
            config.AutoConfirm,
            config.NotifyGroup,
            config.NotifyPhone,
            Telefone.Formatar(config.NotifyPhone),
            [.. config.NotifyRoles],
            config.RequirePlate,
            config.MaxOpenRequestsPerPhone,
            config.MaxRequestsPerIpPerDay,
            config.WelcomeText,
            config.PodeLigar,
            new ApoioDoLinkPublico(
                catalogo,
                Enum.GetValues<VehicleCategory>()
                    .Select(c => new OpcaoRotulada(c.ToString(), Rotulos.Categoria(c)))
                    .ToList(),
                papeisComGente.OrderBy(p => p.ToString(), StringComparer.Ordinal)
                    .Select(p => new OpcaoRotulada(p.ToString(), Rotulos.Papel(p)))
                    .ToList(),
                baiasAtivas,
                grupo is not null,
                unidadesAtivas,
                PublicBookingSettings.MaximoPorFaixa));
    }
}
