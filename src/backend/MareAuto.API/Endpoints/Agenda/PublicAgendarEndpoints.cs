using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Schedule;
using MareAuto.Infrastructure.Services.Storage;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Agenda;

/// <summary>
/// <c>/api/public/agendar/{token}</c> (AGE-06) — AllowAnonymous, política de limite <c>public</c>.
/// É o destino do link que a oficina cola no Instagram, no status do WhatsApp e no Google: o cliente
/// escolhe serviço, veículo, dia e horário sozinho (TELAS §3.32).
///
/// Token de escopo <c>booking</c> assinado sobre <c>PublicBookingSettings.PublicTokenVersion</c>
/// (FUN-11): nada persistido, e "gerar outro link" mata o anterior. Token inválido, de outro escopo
/// ou de versão antiga responde o MESMO <c>404 link_invalido</c> — não se confirma a existência de
/// oficina nenhuma para quem tem um link qualquer. Link VÁLIDO com o agendamento desligado responde
/// <c>409 agendamento_desligado</c> COM o nome e o telefone da oficina: quem tem esse link já o
/// recebeu dela, e o que ele precisa é de um jeito de falar com alguém.
///
/// O que esta rota NUNCA devolve: id de agendamento, nome de outro cliente, quantos horários estão
/// ocupados, quais baias existem, quem é o mecânico. Só as faixas LIVRES e os dados da oficina.
/// </summary>
public sealed class PublicAgendarEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/public/agendar")
            .WithTags("Público")
            .AllowAnonymous()
            .RequireRateLimiting(LimiteDeRequisicoes.Public);

        g.MapGet("/{token}", Consultar);
        g.MapPost("/{token}", Solicitar);
    }

    /// <summary>
    /// <c>GET /api/public/agendar/{token}?servicoIds=a,b</c> — a página inteira num pedido: oficina,
    /// serviços, tipos de veículo aceitos e os dias com as faixas livres. <c>servicoIds</c> entra no
    /// cálculo porque a duração do encaixe sai da soma dos serviços escolhidos.
    /// </summary>
    private static async Task<IResult> Consultar(
        string token, HttpContext ctx, AppDbContext db, IPublicBookingSettingsService configs,
        IPublicBookingService booking, IAvailabilityService disponibilidade, CancellationToken ct)
    {
        var config = await configs.PorTokenAsync(token, ct);
        if (config is null) return LinkInvalido();

        var tenant = await TenantAsync(db, config.TenantId, ct);
        if (tenant is null) return LinkInvalido();

        var oficina = await OficinaAsync(db, tenant, disponibilidade, ct);
        if (!config.Enabled) return Desligado(oficina);

        var servicoIds = LerIds(ctx.Request.Query["servicoIds"]);
        var minutos = await booking.MinutosAsync(config, servicoIds, ct);
        var servicos = await booking.ServicosAsync(config, ct);
        var dias = await booking.DiasAsync(config, minutos, ct);

        return Results.Ok(new AgendarPublicoResponse(
            oficina,
            config.WelcomeText,
            servicos.Select(s => new ServicoPublico(s.Id, s.Nome, s.Minutos, s.Categoria)).ToList(),
            config.Categorias.Select(c => new OpcaoRotulada(c.ToString(), Rotulos.Categoria(c))).ToList(),
            minutos,
            config.MinLeadHours,
            config.MaxLeadDays,
            config.RequirePlate,
            config.AutoConfirm,
            PublicBookingService.MaximoDeServicos,
            dias.Select(d => new DiaPublico(
                    d.Data.ToString("yyyy-MM-dd"),
                    Rotulos.DiaDaSemana((int)d.Data.DayOfWeek),
                    d.Fechado,
                    d.Horarios.Select(h => h.ToString("HH\\:mm")).ToList()))
                .ToList()));
    }

    /// <summary><c>POST /api/public/agendar/{token}</c> — recebe o pedido do cliente.</summary>
    private static async Task<IResult> Solicitar(
        string token, AgendarPublicoRequest req, HttpContext ctx, AppDbContext db,
        IPublicBookingSettingsService configs, IPublicBookingService booking, IAvailabilityService disponibilidade,
        IUnitOfWork uow, CancellationToken ct)
    {
        var config = await configs.PorTokenAsync(token, ct);
        if (config is null) return LinkInvalido();

        var tenant = await TenantAsync(db, config.TenantId, ct);
        if (tenant is null) return LinkInvalido();

        var oficina = await OficinaAsync(db, tenant, disponibilidade, ct);
        if (!config.Enabled) return Desligado(oficina);

        // Campo-armadilha (honeypot): invisível para gente, preenchido por robô de formulário. Nada é
        // gravado e a resposta é a MESMA de um pedido aceito — um 400 ensinaria o robô a tentar de
        // novo sem o campo. Decisão consciente de não ter CAPTCHA: o que segura abuso real é o teto
        // por telefone/IP e a confirmação manual.
        if (!string.IsNullOrWhiteSpace(req.Site))
            return Results.Ok(new AgendarPublicoResultado(
                true,
                nameof(AppointmentStatus.Scheduled),
                Rotulos.StatusDoAgendamento(AppointmentStatus.Scheduled),
                req.Data ?? string.Empty,
                req.Inicio ?? string.Empty,
                PublicBookingService.Protocolo(Guid.CreateVersion7()),
                MensagemDeRecebido(false, oficina.Nome),
                oficina));

        var campos = new Dictionary<string, string>();
        var data = LerData(req.Data);
        if (data is null) campos["data"] = "Escolha o dia.";
        var inicio = LerHora(req.Inicio);
        if (inicio is null) campos["inicio"] = "Escolha o horário.";
        if (campos.Count > 0) return Erros.Validacao(campos);

        var resultado = await booking.SolicitarAsync(config, new PedidoDoLinkPublico(
            req.ServicoIds ?? [],
            req.CategoriaDeVeiculo,
            req.Nome,
            req.Telefone,
            data,
            inicio,
            req.Placa,
            req.VeiculoDescricao,
            req.Observacao,
            Usuario.Ip(ctx)), ct);

        if (!resultado.Ok)
            return resultado.Campos.Count > 0
                ? Erros.Validacao(resultado.Campos, resultado.Erro)
                : Results.Json(new { error = resultado.Erro, code = resultado.Codigo }, statusCode: resultado.Status);

        // Uma transação só: o agendamento, o ActivityLog, o aviso da equipe e a linha do WhatsApp do
        // dono. Se qualquer parte falhar, o cliente não sai da página achando que marcou.
        await uow.CommitAsync(ct);

        var agendamento = resultado.Agendamento!;
        return Results.Ok(new AgendarPublicoResultado(
            true,
            agendamento.Status.ToString(),
            Rotulos.StatusDoAgendamento(agendamento.Status),
            agendamento.Date.ToString("yyyy-MM-dd"),
            agendamento.StartTime.ToString("HH\\:mm"),
            resultado.Protocolo!,
            MensagemDeRecebido(config.AutoConfirm, oficina.Nome),
            oficina));
    }

    // ───────────────────────── Apoio ─────────────────────────

    /// <summary>
    /// A frase que o cliente lê depois de enviar. Com confirmação automática, é compromisso; sem
    /// ela, é PEDIDO — e dizer "agendado" seria mentir para alguém que ainda pode ouvir "não temos
    /// vaga".
    /// </summary>
    private static string MensagemDeRecebido(bool automatica, string oficina) =>
        automatica
            ? $"Horário confirmado! A {oficina} está te esperando."
            : $"Pedido recebido! A {oficina} vai confirmar com você pelo WhatsApp.";

    private static IResult LinkInvalido() =>
        Erros.NotFound("Este link não funciona mais. Peça um novo para a oficina.", CodigosDoLinkPublico.LinkInvalido);

    /// <summary>Link válido, agendamento desligado: devolve a oficina para a página oferecer o WhatsApp.</summary>
    private static IResult Desligado(OficinaPublica oficina) =>
        Results.Json(new
        {
            error = "Esta oficina não está recebendo agendamentos pelo link agora. Fale com ela pelo WhatsApp.",
            code = CodigosDoLinkPublico.AgendamentoDesligado,
            oficina,
        }, statusCode: StatusCodes.Status409Conflict);

    /// <summary>
    /// Oficina do token. <c>IgnoreQueryFilters</c>: a rota é anônima, não há tenant nos claims e o
    /// recorte vem do próprio token. Oficina inativa responde link inválido.
    /// </summary>
    private static async Task<Tenant?> TenantAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var tenant = await db.Tenants.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        return tenant is { IsActive: true } ? tenant : null;
    }

    /// <summary>
    /// Cabeçalho da página: nome, logo, telefone, endereço e os 7 horários — tudo que o cliente
    /// precisa para saber ONDE e QUANDO, e nada além. O fuso vai junto porque toda hora desta
    /// resposta é hora da OFICINA, não do celular de quem abriu (<c>Tenant.Timezone</c>).
    /// </summary>
    private static async Task<OficinaPublica> OficinaAsync(
        AppDbContext db, Tenant tenant, IAvailabilityService disponibilidade, CancellationToken ct)
    {
        var horarios = await disponibilidade.HorariosAsync(tenant.Id, null, ct);
        var fuso = await disponibilidade.FusoAsync(tenant.Id, ct);

        return new OficinaPublica(
            tenant.NomeExibicao,
            EnderecoDeArquivo.Estavel(tenant.LogoUrl),
            tenant.Phone,
            Telefone.Formatar(tenant.Phone),
            Endereco(tenant),
            fuso.Id,
            Enumerable.Range(0, 7).Select(d =>
            {
                horarios.TryGetValue(d, out var h);
                return new HorarioPublico(
                    d,
                    Rotulos.DiaDaSemana(d),
                    h?.OpensAt?.ToString("HH\\:mm"),
                    h?.ClosesAt?.ToString("HH\\:mm"),
                    h?.BreakStart?.ToString("HH\\:mm"),
                    h?.BreakEnd?.ToString("HH\\:mm"),
                    h is null || h.IsClosed);
            }).ToList());
    }

    private static string Endereco(Tenant t)
    {
        var partes = new[]
        {
            string.Join(", ", new[] { t.Street, t.Number }.Where(p => !string.IsNullOrWhiteSpace(p))),
            t.District,
            string.Join("/", new[] { t.City, t.State }.Where(p => !string.IsNullOrWhiteSpace(p))),
        };
        return string.Join(" — ", partes.Where(p => !string.IsNullOrWhiteSpace(p)));
    }

    /// <summary>Lê <c>servicoIds=a,b</c> e <c>servicoIds=a&amp;servicoIds=b</c>; ignora o que não é Guid.</summary>
    private static List<Guid> LerIds(IEnumerable<string?> valores)
    {
        var ids = new List<Guid>();
        foreach (var valor in valores)
        {
            if (string.IsNullOrWhiteSpace(valor)) continue;
            foreach (var parte in valor.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (Guid.TryParse(parte, out var id) && !ids.Contains(id)) ids.Add(id);
            // Teto defensivo: a query é de fora, e a soma de duração não precisa de mil ids.
            if (ids.Count >= 20) break;
        }
        return ids;
    }

    private static DateOnly? LerData(string? valor) =>
        DateOnly.TryParseExact(valor, "yyyy-MM-dd", out var d) ? d : null;

    private static TimeOnly? LerHora(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        if (TimeOnly.TryParseExact(valor, "HH\\:mm", out var h)) return h;
        if (TimeOnly.TryParseExact(valor, "HH\\:mm\\:ss", out h)) return h;
        return null;
    }
}
