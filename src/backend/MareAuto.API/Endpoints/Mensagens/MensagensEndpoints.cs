using System.Text.Json;
using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Messaging;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Mensagens;

/// <summary>
/// <c>/api/mensagens</c> (API §15.1 e §15.2): catálogo de eventos, regras, modelos com prévia,
/// fila de saída (reenviar/cancelar), envio avulso e "Redigir com IA".
/// NENHUMA rota aqui fala com a uazapi: envio é sempre via <c>OutboxMessage</c> + <c>OutboxWorker</c>.
/// </summary>
public sealed class MensagensEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/mensagens").WithTags("Mensagens").RequireAuthorization();

        // §15.1 Regras e modelos
        g.MapGet("/eventos", Eventos);
        g.MapPut("/eventos/{eventKey}/regra", SalvarRegra);
        g.MapPut("/eventos/{eventKey}/templates/{canal}/{audiencia}", SalvarTemplate);
        g.MapPost("/eventos/{eventKey}/templates/{canal}/{audiencia}/restaurar", RestaurarTemplate);
        g.MapPost("/previa", Previa);
        g.MapPost("/teste", Teste).RequireRateLimiting(LimiteDeRequisicoes.IntegracoesTeste);
        g.MapGet("/variaveis", Variaveis);

        // §15.2 Fila
        g.MapGet("/fila", Fila);
        g.MapGet("/fila/{id:guid}", FilaDetalhe);
        g.MapPost("/fila/{id:guid}/reenviar", Reenviar);
        g.MapPost("/fila/{id:guid}/cancelar", Cancelar);
        g.MapPost("/avulsa", Avulsa);
        g.MapPost("/redigir", Redigir).RequireRateLimiting(LimiteDeRequisicoes.Ia);
    }

    // ───────────────────────── §15.1 catálogo ─────────────────────────

    private static async Task<IResult> Eventos(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Mensagens.Templates) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var regras = await db.NotificationRules.AsNoTracking()
            .Where(r => r.TenantId == tenantId).ToDictionaryAsync(r => r.EventKey, ct);
        var templates = await db.MessageTemplates.AsNoTracking()
            .Where(t => t.TenantId == tenantId).ToListAsync(ct);

        var saida = new List<EventoDto>(MessagingSeedDefaults.Eventos.Count);
        foreach (var padrao in MessagingSeedDefaults.Eventos)
        {
            var regra = regras.TryGetValue(padrao.Key, out var r) ? r : MessagingSeedDefaults.NovaRegra(tenantId, padrao);
            var doEvento = templates.Where(t => t.EventKey == padrao.Key)
                .OrderBy(t => t.Audience).ThenBy(t => t.Channel)
                .Select(Mapear).ToList();

            saida.Add(new EventoDto(
                padrao.Key, padrao.Rotulo, padrao.Grupo, padrao.Descricao,
                VariaveisDoEvento(padrao), Mapear(regra), doEvento));
        }

        return Results.Ok(saida);
    }

    private static async Task<IResult> SalvarRegra(string eventKey, SalvarRegraRequest req, HttpContext ctx,
        AppDbContext db, IActivityLogger log, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Mensagens.Regras) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var padrao = MessagingSeedDefaults.Buscar(eventKey);
        if (padrao is null) return Erros.NotFound("Este evento não existe no catálogo de mensagens.");

        var regra = await db.NotificationRules.FirstOrDefaultAsync(r => r.TenantId == tenantId && r.EventKey == eventKey, ct);
        if (regra is null)
        {
            regra = MessagingSeedDefaults.NovaRegra(tenantId, padrao);
            db.NotificationRules.Add(regra);
        }

        var campos = new Dictionary<string, string>();

        if (req.Canais is not null)
        {
            var canais = new List<NotificationChannel>();
            foreach (var nome in req.Canais)
            {
                if (!NotificationChannels.TryParse(nome, out var canal)) campos["canais"] = $"Canal desconhecido: {nome}.";
                else canais.Add(canal);
            }
            if (campos.Count == 0) regra.DefinirCanais(canais);
        }

        if (req.Papeis is not null)
        {
            var papeis = LerPapeis(req.Papeis, campos, "papeis");
            if (papeis is not null) regra.DefinirPapeis(papeis);
        }

        if (req.PapeisFallback is not null)
        {
            var papeis = LerPapeis(req.PapeisFallback, campos, "papeisFallback");
            if (papeis is not null) regra.DefinirPapeisFallback(papeis);
        }

        if (req.Janela is not null)
        {
            if (!Enum.TryParse<WindowKind>(req.Janela, true, out var janela)) campos["janela"] = "Use Customer, Team ou None.";
            else regra.WindowKind = janela;
        }

        if (req.Severidade is not null)
        {
            if (!Enum.TryParse<NotificationSeverity>(req.Severidade, true, out var sev)) campos["severidade"] = "Use Info, Warning ou Critical.";
            else regra.Severity = sev;
        }

        if (req.DedupeMin is < 0) campos["dedupeMin"] = "O dedupe não pode ser negativo.";
        if (req.CoalesceMin is < 0) campos["coalesceMin"] = "A coalescência não pode ser negativa.";
        if (campos.Count > 0) return Erros.Validacao(campos);

        if (req.Enabled is bool ligado) regra.Enabled = ligado;
        if (req.GrupoJid is not null) regra.GroupJid = string.IsNullOrWhiteSpace(req.GrupoJid) ? null : req.GrupoJid.Trim();
        // `dedupeUmaVezPorEntidade` é o jeito de mandar null explicitamente num JSON de PUT parcial.
        if (req.DedupeUmaVezPorEntidade == true) regra.DedupeWindowMinutes = null;
        else if (req.DedupeMin is int d) regra.DedupeWindowMinutes = d;
        if (req.CoalesceMin is int c) regra.CoalesceMinutes = c;
        if (req.Marketing is bool m) regra.IsMarketing = m;

        regra.IsSystemDefault = false; // a oficina mexeu: o seed não sobrescreve mais
        log.Log("NotificationRule", regra.Id, "regra.salva", new { eventKey, regra.Enabled, regra.Channels, regra.Roles });
        await db.SaveChangesAsync(ct);

        return Results.Ok(Mapear(regra));
    }

    private static async Task<IResult> SalvarTemplate(string eventKey, string canal, string audiencia,
        SalvarTemplateRequest req, HttpContext ctx, AppDbContext db, IActivityLogger log, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Mensagens.Templates) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        if (!MessagingSeedDefaults.Existe(eventKey)) return Erros.NotFound("Este evento não existe no catálogo de mensagens.");
        if (!Enum.TryParse<TemplateChannel>(canal, true, out var canalEnum)) return Erros.BadRequest("Canal inválido. Use WhatsApp, InApp ou Email.");
        if (!Enum.TryParse<Audience>(audiencia, true, out var audienciaEnum)) return Erros.BadRequest("Público inválido. Use Customer ou Team.");

        var corpo = req.Corpo?.Trim() ?? string.Empty;
        if (corpo.Length == 0) return Erros.BadRequest("Escreva o texto da mensagem.");
        if (corpo.Length > MessageTemplate.TamanhoMaximo)
            return Erros.BadRequest($"O texto passou de {MessageTemplate.TamanhoMaximo} caracteres. Encurte a mensagem.");

        var template = await db.MessageTemplates.FirstOrDefaultAsync(
            t => t.TenantId == tenantId && t.EventKey == eventKey && t.Channel == canalEnum && t.Audience == audienciaEnum, ct);

        if (template is null)
        {
            template = new MessageTemplate { TenantId = tenantId, EventKey = eventKey, Channel = canalEnum, Audience = audienciaEnum };
            db.MessageTemplates.Add(template);
        }

        template.Body = corpo;
        template.Subject = string.IsNullOrWhiteSpace(req.Assunto) ? null : req.Assunto.Trim();
        template.IsSystemDefault = false;
        template.UpdatedByUserId = Usuario.UserId(ctx);

        var avisos = MessagingVariables.Avisos(corpo);
        log.Log("MessageTemplate", template.Id, "modelo.salvo", new { eventKey, canal, audiencia, avisos });
        await db.SaveChangesAsync(ct);

        return Results.Ok(new SalvarTemplateResponse(Mapear(template), avisos));
    }

    private static async Task<IResult> RestaurarTemplate(string eventKey, string canal, string audiencia,
        HttpContext ctx, AppDbContext db, IActivityLogger log, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Mensagens.Templates) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var padrao = MessagingSeedDefaults.Buscar(eventKey);
        if (padrao is null) return Erros.NotFound("Este evento não existe no catálogo de mensagens.");
        if (!Enum.TryParse<TemplateChannel>(canal, true, out var canalEnum)) return Erros.BadRequest("Canal inválido.");
        if (!Enum.TryParse<Audience>(audiencia, true, out var audienciaEnum)) return Erros.BadRequest("Público inválido.");

        var original = padrao.Templates.FirstOrDefault(t => t.Canal == canalEnum && t.Audiencia == audienciaEnum);
        if (original is null) return Erros.NotFound("Este evento não tem modelo padrão para este canal.");

        var template = await db.MessageTemplates.FirstOrDefaultAsync(
            t => t.TenantId == tenantId && t.EventKey == eventKey && t.Channel == canalEnum && t.Audience == audienciaEnum, ct);

        if (template is null)
        {
            template = MessagingSeedDefaults.NovoTemplate(tenantId, eventKey, original);
            db.MessageTemplates.Add(template);
        }
        else
        {
            template.Body = original.Corpo;
            template.Subject = original.Assunto;
            template.IsSystemDefault = true;
            template.UpdatedByUserId = Usuario.UserId(ctx);
        }

        log.Log("MessageTemplate", template.Id, "modelo.restaurado", new { eventKey, canal, audiencia });
        await db.SaveChangesAsync(ct);
        return Results.Ok(Mapear(template));
    }

    /// <summary>Prévia com dados FICTÍCIOS (MSG-03): a tela mostra o balão e os avisos antes de salvar.</summary>
    private static IResult Previa(PreviaRequest req, HttpContext ctx, ITemplateRenderer renderer)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Mensagens.Templates) is { } erro) return erro;

        var corpo = req.Corpo ?? string.Empty;
        var resultado = renderer.Render(corpo, MessagingVariables.Exemplo());
        // O aviso usa o CATÁLOGO (não só o que faltou no exemplo): é o que a tela precisa dizer.
        return Results.Ok(new PreviaResponse(resultado.Text, MessagingVariables.Avisos(corpo), resultado.Truncated));
    }

    /// <summary>"Enviar teste para mim": entra na fila para o telefone do próprio usuário.</summary>
    private static async Task<IResult> Teste(TesteRequest req, HttpContext ctx, AppDbContext db,
        ITemplateRenderer renderer, IActivityLogger log, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Mensagens.Templates) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);
        var userId = Usuario.UserId(ctx);

        var padrao = MessagingSeedDefaults.Buscar(req.EventKey);
        if (padrao is null) return Erros.NotFound("Este evento não existe no catálogo de mensagens.");

        var usuario = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == userId, ct);
        var telefone = Telefone.Normalizar(usuario?.Phone);
        if (telefone is null)
            return Erros.BadRequest("Você não tem um WhatsApp cadastrado no seu perfil. Adicione o número em Perfil e tente de novo.",
                Erros.Codigos.TelefoneInvalido);

        var canal = req.Canal is not null && Enum.TryParse<TemplateChannel>(req.Canal, true, out var c) ? c : TemplateChannel.WhatsApp;
        var template = await db.MessageTemplates.AsNoTracking().FirstOrDefaultAsync(
            t => t.TenantId == tenantId && t.EventKey == req.EventKey && t.Channel == canal, ct);

        var corpoBase = template?.Body
            ?? padrao.Templates.FirstOrDefault(t => t.Canal == canal)?.Corpo
            ?? padrao.Templates.FirstOrDefault()?.Corpo;
        if (corpoBase is null) return Erros.BadRequest("Este evento não tem modelo para enviar teste.");

        var texto = "[teste] " + renderer.Render(corpoBase, MessagingVariables.Exemplo()).Text;

        var mensagem = new OutboxMessage
        {
            TenantId = tenantId,
            Channel = OutboxChannel.WhatsAppText,
            Destination = telefone,
            Body = texto.Length > MessageTemplate.TamanhoMaximo ? texto[..MessageTemplate.TamanhoMaximo] : texto,
            EventKey = req.EventKey,
            EntityType = "AppUser",
            EntityId = userId,
            DedupeKey = DedupePolicy.Chave(tenantId, req.EventKey + ".teste", "AppUser", userId, telefone, nameof(NotificationChannel.WhatsAppTeam)),
            ScheduledFor = DateTime.UtcNow,
            Status = OutboxStatus.Pending,
            CreatedByUserId = userId,
        };
        db.OutboxMessages.Add(mensagem);
        log.Log("OutboxMessage", mensagem.Id, "mensagem.teste", new { req.EventKey, canal = canal.ToString() });
        await db.SaveChangesAsync(ct);

        return Results.Ok(new AvulsaResponse(mensagem.Id, mensagem.Status.ToString(), mensagem.ScheduledFor,
            Telefone.Mascarar(telefone)));
    }

    private static IResult Variaveis(HttpContext ctx)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Mensagens.Templates) is { } erro) return erro;
        return Results.Ok(MessagingVariables.Todas
            .Select(v => new VariavelDto(v.Nome, v.Grupo, v.Descricao, TemplateRenderer.Formatar(v.Exemplo), v.SoEmBloco))
            .ToList());
    }

    // ───────────────────────── §15.2 fila ─────────────────────────

    private static async Task<IResult> Fila(HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        var entidadeTipo = ctx.Request.Query["entidadeTipo"].FirstOrDefault();
        var entidadeIdTexto = ctx.Request.Query["entidadeId"].FirstOrDefault();
        var temEntidadeId = Guid.TryParse(entidadeIdTexto, out var entidadeId);
        var porEntidade = !string.IsNullOrWhiteSpace(entidadeTipo) && temEntidadeId;

        // A aba Mensagens da OS usa entidadeTipo/entidadeId e é liberada a quem tem os.ver (API §15.2).
        var chave = porEntidade ? Permissoes.Os.Ver : Permissoes.Mensagens.Fila;
        if (Permissoes.Exigir(ctx, chave) is { } erro) return erro;

        var tenantId = Usuario.Tenant(ctx);
        var p = Paginacao.Ler(ctx.Request);
        var q = db.OutboxMessages.AsNoTracking().Where(m => m.TenantId == tenantId);

        if (porEntidade)
            q = q.Where(m => m.EntityType == entidadeTipo && m.EntityId == entidadeId);

        var status = ctx.Request.Query["status"].FirstOrDefault();
        if (Enum.TryParse<OutboxStatus>(status, true, out var statusEnum)) q = q.Where(m => m.Status == statusEnum);

        var canal = ctx.Request.Query["canal"].FirstOrDefault();
        if (Enum.TryParse<OutboxChannel>(canal, true, out var canalEnum)) q = q.Where(m => m.Channel == canalEnum);

        if (Guid.TryParse(ctx.Request.Query["clienteId"].FirstOrDefault(), out var clienteId))
            q = q.Where(m => m.CustomerId == clienteId);

        var eventKey = ctx.Request.Query["eventKey"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(eventKey)) q = q.Where(m => m.EventKey == eventKey);

        if (DateTime.TryParse(ctx.Request.Query["de"].FirstOrDefault(), out var de))
            q = q.Where(m => m.CreatedAt >= de.ToUniversalTime());
        if (DateTime.TryParse(ctx.Request.Query["ate"].FirstOrDefault(), out var ate))
            q = q.Where(m => m.CreatedAt < ate.ToUniversalTime().AddDays(1));

        if (p.Q is { Length: > 0 } busca)
            q = q.Where(m => EF.Functions.Like(m.Body, $"%{busca}%") || EF.Functions.Like(m.Destination, $"%{busca}%"));

        var total = await q.CountAsync(ct);
        var itens = await q.OrderByDescending(m => m.CreatedAt).Aplicar(p).ToListAsync(ct);

        var agora = DateTime.UtcNow;
        var ontem = agora.AddDays(-1);
        var contadores = new FilaContadoresDto(
            Pendentes: await db.OutboxMessages.CountAsync(m => m.TenantId == tenantId && m.Status == OutboxStatus.Pending, ct),
            AguardandoJanela: await db.OutboxMessages.CountAsync(m => m.TenantId == tenantId && m.Status == OutboxStatus.Pending && m.ScheduledFor > agora, ct),
            Falhas24h: await db.OutboxMessages.CountAsync(m => m.TenantId == tenantId && m.Status == OutboxStatus.Failed && m.CreatedAt >= ontem, ct),
            Suprimidas24h: await db.OutboxMessages.CountAsync(m => m.TenantId == tenantId && m.Status == OutboxStatus.Suppressed && m.CreatedAt >= ontem, ct));

        var podeVerTelefone = Permissoes.Pode(ctx, Permissoes.Clientes.TelefoneCompleto);
        return Results.Ok(new FilaResponse(itens.Select(m => Mapear(m, podeVerTelefone)).ToList(), total, p.Page, p.PageSize, contadores));
    }

    private static async Task<IResult> FilaDetalhe(Guid id, HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Mensagens.Fila) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var m = await db.OutboxMessages.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
        if (m is null) return Erros.NotFound("Mensagem não encontrada na fila.");

        var podeVerTelefone = Permissoes.Pode(ctx, Permissoes.Clientes.TelefoneCompleto);
        return Results.Ok(new FilaDetalheDto(Mapear(m, podeVerTelefone), m.Body, m.MediaUrl, m.LastError, m.CustomerId));
    }

    /// <summary>Reenviar ignora dedupe e coalescência (MSG-05 item 6) — mas nunca o opt-out, reconferido no envio.</summary>
    private static async Task<IResult> Reenviar(Guid id, HttpContext ctx, AppDbContext db, IActivityLogger log, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Mensagens.Fila) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var m = await db.OutboxMessages.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
        if (m is null) return Erros.NotFound("Mensagem não encontrada na fila.");
        if (m.Status is not (OutboxStatus.Failed or OutboxStatus.Suppressed or OutboxStatus.Cancelled))
            return Erros.BadRequest("Só dá para reenviar mensagens que falharam, foram suprimidas ou canceladas.");

        m.Status = OutboxStatus.Pending;
        m.SuppressedReason = null;
        m.Attempts = 0;
        m.NextAttemptAt = null;
        m.LastError = null;
        m.ScheduledFor = DateTime.UtcNow;
        // Chave nova: o reenvio manual não deve bater no dedupe da mensagem original.
        m.DedupeKey = $"{m.DedupeKey}|reenvio:{DateTime.UtcNow:yyyyMMddHHmmss}";
        if (m.DedupeKey.Length > 200) m.DedupeKey = m.DedupeKey[^200..];

        log.Log("OutboxMessage", m.Id, "mensagem.reenviada", new { m.EventKey, m.Destination });
        await db.SaveChangesAsync(ct);
        return Results.Ok(new AvulsaResponse(m.Id, m.Status.ToString(), m.ScheduledFor, Mascarar(m.Destination, false)));
    }

    private static async Task<IResult> Cancelar(Guid id, HttpContext ctx, AppDbContext db, IActivityLogger log, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Mensagens.Fila) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var m = await db.OutboxMessages.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, ct);
        if (m is null) return Erros.NotFound("Mensagem não encontrada na fila.");
        if (m.Status is not (OutboxStatus.Pending or OutboxStatus.Retry))
            return Erros.BadRequest("Só dá para cancelar mensagens que ainda não saíram.");

        m.Status = OutboxStatus.Cancelled;
        m.SuppressedReason = SuppressedReason.Cancelled;
        m.NextAttemptAt = null;

        log.Log("OutboxMessage", m.Id, "mensagem.cancelada", new { m.EventKey, m.Destination });
        await db.SaveChangesAsync(ct);
        return Results.Ok(new AvulsaResponse(m.Id, m.Status.ToString(), m.ScheduledFor, Mascarar(m.Destination, false)));
    }

    /// <summary>
    /// Envio avulso (<c>POST /api/mensagens/avulsa</c>): publica <c>service_order.manual_message</c> e
    /// deixa o despachante aplicar janela e consentimento — ninguém pula a fila.
    /// </summary>
    private static async Task<IResult> Avulsa(AvulsaRequest req, HttpContext ctx, AppDbContext db,
        IMessagingLookup lookup, IUnitOfWork uow, IActivityLogger log, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Mensagens.EnviarAvulsa) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var texto = req.Texto?.Trim() ?? string.Empty;
        if (texto.Length == 0) return Erros.BadRequest("Escreva a mensagem antes de enviar.");
        if (texto.Length > MessageTemplate.TamanhoMaximo)
            return Erros.BadRequest($"A mensagem passou de {MessageTemplate.TamanhoMaximo} caracteres. Encurte o texto.");
        if (req.ClienteId is null && string.IsNullOrWhiteSpace(req.Telefone))
            return Erros.BadRequest("Informe o cliente ou o telefone de destino.");

        string? telefone = null;
        var clienteId = req.ClienteId;

        if (clienteId is Guid id)
        {
            var cliente = await lookup.ClienteAsync(tenantId, id, ct);
            if (cliente is null) return Erros.NotFound("Cliente não encontrado.");
            telefone = Telefone.Normalizar(req.Telefone) ?? Telefone.Normalizar(cliente.Telefone);
        }
        else
        {
            telefone = Telefone.Normalizar(req.Telefone);
            IReadOnlyList<ClienteMensagens> achados = telefone is null
                ? []
                : await lookup.ClientesPorTelefoneAsync(tenantId, telefone, ct);
            clienteId = achados.FirstOrDefault()?.Id;
        }

        if (telefone is null)
            return Erros.BadRequest("Telefone inválido. Use DDD + número (ex.: (85) 99999-0000).", Erros.Codigos.TelefoneInvalido);
        if (clienteId is null)
            return Erros.BadRequest("Esse telefone não está em nenhum cliente. Cadastre o cliente antes de enviar.");

        // Idempotency-Key (API §0): a mesma chave não cria segunda mensagem.
        var idempotencia = ctx.Request.Headers["Idempotency-Key"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(idempotencia))
        {
            var ja = await db.OutboxMessages.AsNoTracking()
                .FirstOrDefaultAsync(m => m.TenantId == tenantId && m.IdempotencyKey == idempotencia, ct);
            if (ja is not null)
                return Results.Ok(new AvulsaResponse(ja.Id, ja.Status.ToString(), ja.ScheduledFor, Mascarar(ja.Destination, false)));
        }

        var evento = new ServiceOrderManualMessageEvent(tenantId, clienteId.Value, texto, telefone, req.OsId,
            Usuario.UserId(ctx), req.MidiaUrl, req.MidiaTipo, req.MidiaNome);
        if (!string.IsNullOrWhiteSpace(idempotencia))
            ((Dictionary<string, object?>)evento.Variables)[DomainEventKeys.IdempotencyKey] = idempotencia;

        db.AddEvent(evento);
        log.Log(req.OsId is null ? "Customer" : "ServiceOrder", req.OsId ?? clienteId.Value, "mensagem.avulsa",
            new { clienteId, tamanho = texto.Length, comMidia = req.MidiaUrl is not null }, highlight: true);

        await uow.CommitAsync(ct);

        var criada = await db.OutboxMessages.AsNoTracking()
            .Where(m => m.TenantId == tenantId && m.CustomerId == clienteId && m.EventKey == ServiceOrderManualMessageEvent.Key)
            .OrderByDescending(m => m.CreatedAt)
            .FirstOrDefaultAsync(ct);

        return criada is null
            ? Erros.BadRequest("A mensagem não entrou na fila. Confira o consentimento do cliente em Clientes › Consentimentos.")
            : Results.Ok(new AvulsaResponse(criada.Id, criada.Status.ToString(), criada.ScheduledFor, Mascarar(criada.Destination, false)));
    }

    /// <summary>
    /// "Redigir com IA" (IA-03; MSG-12): devolve TEXTO para a pessoa revisar. Nada é enviado aqui.
    /// Sem IA configurada (ou com erro), cai no modelo do evento mais próximo do objetivo.
    /// </summary>
    private static async Task<IResult> Redigir(RedigirRequest req, HttpContext ctx, AppDbContext db,
        IKyLlmClient ia, ITemplateRenderer renderer, IMessagingLookup lookup, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Mensagens.EnviarAvulsa) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var objetivo = (req.Objetivo ?? "livre").Trim().ToLowerInvariant();
        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        var oficina = tenant?.NomeExibicao ?? "a oficina";

        var os = req.OsId is Guid osId ? await lookup.OsAsync(tenantId, osId, ct) : null;
        var cliente = os is not null ? await lookup.ClienteAsync(tenantId, os.CustomerId, ct) : null;
        var primeiroNome = cliente?.PrimeiroNome ?? ClienteMensagens.PrimeiroNomeDe(req.ClienteNome);

        if (ia.IsConfigured(tenantId))
        {
            var system =
                $"Escreva uma mensagem de WhatsApp em português do Brasil, em nome da oficina {oficina}, para o cliente {primeiroNome}, " +
                "com o objetivo informado. Até 4 linhas, cordial, direta, sem jargão técnico sem explicação, no máximo 1 emoji, " +
                "sem promessas de prazo ou preço que não estejam no contexto. Termine com uma pergunta ou próximo passo claro. " +
                "Responda SOMENTE JSON {\"mensagem\": string, \"tom\": string}.";

            var user = JsonSerializer.Serialize(new
            {
                objetivo,
                instrucaoLivre = req.Contexto,
                contexto = new
                {
                    os = os is null ? null : new { numero = os.Numero, status = os.Status },
                    cliente = new { primeiroNome },
                },
            });

            var resultado = await ia.CompleteJsonAsync(tenantId, AiUseCase.MessageDraft, system, user,
                new KyLlmOptions(Temperature: 0.7, Timeout: TimeSpan.FromSeconds(15)), ct);

            if (resultado is { Ok: true, Json: not null }
                && resultado.Json.RootElement.TryGetProperty("mensagem", out var mensagem)
                && mensagem.GetString() is { Length: > 0 } texto)
            {
                var tom = resultado.Json.RootElement.TryGetProperty("tom", out var t) ? t.GetString() ?? "cordial" : "cordial";
                return Results.Ok(new RedigirResponse(Encurtar(texto), tom, Fallback: false));
            }
        }

        // Fallback determinístico: o modelo do evento mais próximo, renderizado com o que sabemos.
        var eventoBase = EventoDoObjetivo(objetivo);
        var vars = new Dictionary<string, object?>(MessagingVariables.Exemplo(), StringComparer.Ordinal)
        {
            ["cliente.primeiroNome"] = primeiroNome,
            ["oficina.nome"] = oficina,
        };
        if (os is not null) vars["os.numero"] = os.Numero;

        var template = await db.MessageTemplates.AsNoTracking().FirstOrDefaultAsync(
            x => x.TenantId == tenantId && x.EventKey == eventoBase && x.Channel == TemplateChannel.WhatsApp && x.Audience == Audience.Customer, ct);
        var corpo = template?.Body
            ?? MessagingSeedDefaults.Buscar(eventoBase)?.Templates.FirstOrDefault(t => t.Audiencia == Audience.Customer)?.Corpo
            ?? $"Olá {{{{cliente.primeiroNome}}}}! Aqui é a {{{{oficina.nome}}}}. Podemos falar sobre o seu veículo?";

        return Results.Ok(new RedigirResponse(Encurtar(renderer.Render(corpo, vars).Text), "cordial", Fallback: true));
    }

    /// <summary>Objetivo de IA-03 → evento cujo modelo serve de rascunho sem IA.</summary>
    private static string EventoDoObjetivo(string objetivo) => objetivo switch
    {
        "avisar_atraso" => "service_order.eta_changed",
        "explicar_orcamento" => "quote.sent",
        "pedir_autorizacao_item" => "quote.additional_authorization",
        "cobrar_com_delicadeza" => "receivable.overdue",
        "agradecer" => "service_order.delivered",
        "confirmar_agendamento" => "appointment.created",
        _ => "post_delivery.follow_up",
    };

    // ───────────────────────── mapeamento ─────────────────────────

    private static RegraDto Mapear(NotificationRule r) => new(
        r.Enabled,
        r.Channels,
        r.Roles,
        r.FallbackRoles ?? [],
        r.GroupJid,
        r.WindowKind.ToString(),
        Rotulos.Janela(r.WindowKind),
        r.DedupeWindowMinutes,
        r.CoalesceMinutes,
        r.IsMarketing,
        r.Severity.ToString(),
        Rotulos.Severidade(r.Severity),
        r.IsSystemDefault);

    private static TemplateDto Mapear(MessageTemplate t) => new(
        t.Id,
        t.Channel.ToString(),
        Rotulos.CanalDeModelo(t.Channel),
        t.Audience.ToString(),
        Rotulos.Audiencia(t.Audience),
        t.Subject,
        t.Body,
        t.IsSystemDefault,
        MessagingVariables.Avisos(t.Body));

    private static FilaItemDto Mapear(OutboxMessage m, bool telefoneCompleto) => new(
        m.Id,
        m.CreatedAt,
        m.ScheduledFor,
        Mascarar(m.Destination, telefoneCompleto),
        m.EventKey,
        MessagingSeedDefaults.Buscar(m.EventKey)?.Rotulo ?? m.EventKey,
        m.Channel.ToString(),
        Rotulos.CanalDaFila(m.Channel),
        m.Status.ToString(),
        Rotulos.StatusDaFila(m.Status),
        m.SuppressedReason is null ? null : Rotulos.MotivoDeSupressao(m.SuppressedReason),
        m.Attempts,
        m.LastError,
        m.SentAt,
        m.ProviderMessageId,
        m.IsMarketing,
        m.EntityType is null || m.EntityId is null ? null : new EntidadeDto(m.EntityType, m.EntityId.Value, RotuloDaEntidade(m.EntityType)));

    private static string RotuloDaEntidade(string tipo) => tipo switch
    {
        "ServiceOrder" => "Ordem de serviço",
        "Quote" => "Orçamento",
        "Customer" => "Cliente",
        "Appointment" => "Agendamento",
        "AppUser" => "Usuário",
        "OutboxMessage" => "Fila de mensagens",
        "IntegrationSetting" => "Integração",
        _ => tipo,
    };

    /// <summary>Destino na lista: telefone mascarado para quem não tem <c>clientes.telefone_completo</c>.</summary>
    private static string Mascarar(string destino, bool completo)
    {
        if (destino.Contains('@') && !Telefone.EhGrupo(destino))
        {
            // E-mail: mostra a primeira letra e o domínio.
            var partes = destino.Split('@');
            return partes[0].Length <= 1 ? destino : $"{partes[0][0]}***@{partes[1]}";
        }
        if (Telefone.EhGrupo(destino)) return "Grupo da oficina";
        if (completo) return Telefone.Formatar(destino);
        var mascarado = Telefone.Mascarar(destino);
        return mascarado.Length == 0 ? destino : mascarado;
    }

    private static IReadOnlyList<string> VariaveisDoEvento(MessagingSeedDefaults.EventoPadrao padrao)
    {
        var citadas = padrao.Templates.SelectMany(t => TemplateRenderer.Citadas(t.Corpo))
            .Concat(padrao.Templates.SelectMany(t => TemplateRenderer.Citadas(t.Assunto)))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return citadas.Count > 0 ? citadas : MessagingVariables.Todas.Select(v => v.Nome).Take(12).ToList();
    }

    private static List<UserRole>? LerPapeis(IReadOnlyList<string> nomes, Dictionary<string, string> campos, string campo)
    {
        var papeis = new List<UserRole>();
        foreach (var nome in nomes)
        {
            if (!UserRoles.TryParse(nome, out var papel)) { campos[campo] = $"Papel desconhecido: {nome}."; return null; }
            papeis.Add(papel);
        }
        return papeis;
    }

    private static string Encurtar(string texto) =>
        texto.Length <= MessageTemplate.TamanhoMaximo ? texto.Trim() : texto[..MessageTemplate.TamanhoMaximo].Trim();
}
