using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Integrations;
using MareAuto.Infrastructure.Services.Meta;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Messaging;

/// <summary>
/// O despachante REAL (MSG-01; NOTIFICACOES §7), que substitui o <c>NoopNotificationDispatcher</c> da
/// fundação. Para cada evento de domínio: carrega a <c>NotificationRule</c> do tenant → resolve
/// destinatários → confere consentimento → renderiza o template do canal → calcula a janela →
/// aplica dedupe, coalescência e teto de marketing → grava <c>Notification</c> (sino) e
/// <c>OutboxMessage</c> (<c>Pending</c>) + <c>ActivityLog</c>.
///
/// Nada aqui chama a uazapi: quem envia é o <c>OutboxWorker</c>. E nada aqui dá
/// <c>SaveChanges</c>: roda DENTRO do <c>IUnitOfWork.CommitAsync</c>, na mesma transação da mutação —
/// se a mutação voltar atrás, nenhuma mensagem nasce.
/// </summary>
public sealed class NotificationDispatcher : INotificationDispatcher
{
    private readonly AppDbContext _db;
    private readonly RecipientResolver _destinatarios;
    private readonly ITemplateRenderer _renderer;
    private readonly ISendWindowCalculator _janela;
    private readonly DedupePolicy _dedupe;
    private readonly IActivityLogger _log;
    private readonly IPublicLinkTokens _tokens;
    private readonly IConfiguration _cfg;
    private readonly IIntegrationSettingsReader? _integracoes;
    private readonly ILogger<NotificationDispatcher> _logger;

    /// <summary>
    /// Chaves de dedupe já usadas NESTE escopo: duas mutações na mesma transação não enxergam as
    /// linhas uma da outra pelo banco (nada foi salvo ainda), então a memória segura a repetição.
    /// </summary>
    private readonly HashSet<string> _chavesDoEscopo = new(StringComparer.Ordinal);

    public NotificationDispatcher(
        AppDbContext db,
        RecipientResolver destinatarios,
        ITemplateRenderer renderer,
        ISendWindowCalculator janela,
        DedupePolicy dedupe,
        IActivityLogger log,
        IPublicLinkTokens tokens,
        IConfiguration cfg,
        ILogger<NotificationDispatcher> logger,
        IIntegrationSettingsReader? integracoes = null)
    {
        _db = db;
        _destinatarios = destinatarios;
        _renderer = renderer;
        _janela = janela;
        _dedupe = dedupe;
        _log = log;
        _tokens = tokens;
        _cfg = cfg;
        _logger = logger;
        _integracoes = integracoes;
    }

    public async Task DispatchAsync(IDomainEvent evento, CancellationToken ct)
    {
        var agora = DateTime.UtcNow;
        var tenantId = evento.TenantId;

        var regra = await RegraAsync(tenantId, evento.EventKey, ct);
        if (regra is null)
        {
            _logger.LogWarning("Evento {EventKey} sem regra no catálogo: nada despachado.", evento.EventKey);
            return;
        }
        if (!regra.Enabled || regra.Channels.Length == 0) return;

        var tenant = await _db.Tenants.IgnoreQueryFilters().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        var settings = await _db.TenantSettings.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct)
                       ?? new TenantSettings { TenantId = tenantId };
        var fusoId = tenant?.Timezone ?? Tenant.FusoPadrao;

        var cliente = await _destinatarios.ClienteAsync(tenantId, evento, ct);
        var equipe = await _destinatarios.EquipeAsync(tenantId, regra, evento, ct);

        var templates = await TemplatesAsync(tenantId, evento.EventKey, ct);
        var padrao = MessagingSeedDefaults.Buscar(evento.EventKey);
        // {{link.agenda}} custa uma consulta a mais: só paga o evento cujo texto realmente cita a
        // variável (na prática, `maintenance.due` e o que a oficina editar). Por isso vem DEPOIS
        // dos templates — é o corpo deles que decide.
        var linkDaAgenda = CitaAgenda(templates, padrao) ? await LinkDeAgendamentoAsync(tenantId, ct) : null;
        var vars = MontarVariaveis(evento, tenant, cliente, linkDaAgenda);
        var link = Link(evento);
        var reativo = evento.IsReactive;

        var criadas = 0;

        foreach (var canal in regra.Canais)
        {
            ct.ThrowIfCancellationRequested();
            criadas += canal switch
            {
                NotificationChannel.InApp =>
                    await SinoAsync(tenantId, regra, evento, equipe, templates, padrao, vars, link, fusoId, ct),
                NotificationChannel.WhatsAppCustomer =>
                    await ClienteWhatsAppAsync(tenantId, regra, evento, cliente, templates, vars, settings, fusoId, reativo, ct),
                NotificationChannel.WhatsAppTeam =>
                    await EquipeWhatsAppAsync(tenantId, regra, evento, equipe, templates, padrao, vars, settings, fusoId, reativo, ct),
                NotificationChannel.WhatsAppGroup =>
                    await GrupoAsync(tenantId, regra, evento, templates, padrao, vars, settings, fusoId, ct),
                NotificationChannel.Email =>
                    await EmailAsync(tenantId, regra, evento, equipe, templates, padrao, vars, ct),
                _ => 0,
            };
        }

        _log.Log(tenantId, evento.ActorId, evento.ActorId is null ? ActivityLogger.AtorSistema : "Usuário",
            "NotificationRule", regra.Id, "evento.despachado",
            new { evento = evento.EventKey, entidade = evento.EntityType, entidadeId = evento.EntityId, mensagens = criadas });
    }

    // ───────────────────────── canais ─────────────────────────

    /// <summary>Sino in-app: uma <c>Notification</c> por usuário; não lida com a mesma chave é atualizada.</summary>
    private async Task<int> SinoAsync(Guid tenantId, NotificationRule regra, IDomainEvent evento,
        IReadOnlyList<RecipientResolver.Membro> equipe, IReadOnlyList<MessageTemplate> templates,
        MessagingSeedDefaults.EventoPadrao? padrao, IReadOnlyDictionary<string, object?> vars, string link,
        string fusoId, CancellationToken ct)
    {
        if (equipe.Count == 0) return 0;

        var template = Escolher(templates, TemplateChannel.InApp, Audience.Team);
        var fuso = FusoHorario.Obter(fusoId);
        var corpo = template is null
            ? padrao?.Descricao ?? evento.EventKey
            : _renderer.Render(template.Body, vars, fuso).Text;
        var titulo = RecipientResolver.Texto(evento, DomainEventKeys.TituloPronto)
                     ?? (template?.Subject is { Length: > 0 } s ? _renderer.Render(s, vars, fuso).Text : padrao?.Rotulo ?? evento.EventKey);

        var criadas = 0;
        foreach (var membro in equipe)
        {
            var preferencia = await _destinatarios.PreferenciaAsync(tenantId, membro.Id, evento.EventKey, ct);
            if (preferencia is { InApp: false }) continue;

            var chave = DedupePolicy.Chave(tenantId, evento.EventKey, evento.EntityType, evento.EntityId,
                membro.Id.ToString(), nameof(NotificationChannel.InApp));

            var existente = await _db.Notifications.IgnoreQueryFilters()
                .FirstOrDefaultAsync(n => n.TenantId == tenantId && n.UserId == membro.Id && n.DedupeKey == chave && n.ReadAt == null, ct);

            if (existente is not null)
            {
                existente.Title = Corta(titulo, 120);
                existente.Body = Corta(corpo, 500);
                existente.Severity = regra.Severity;
                existente.Link = Corta(link, 300);
                existente.CreatedAt = DateTime.UtcNow; // volta para o topo da lista
                continue;
            }

            _db.Notifications.Add(new Notification
            {
                TenantId = tenantId,
                UserId = membro.Id,
                EventKey = evento.EventKey,
                Title = Corta(titulo, 120),
                Body = Corta(corpo, 500),
                Severity = regra.Severity,
                EntityType = evento.EntityType,
                EntityId = evento.EntityId,
                Link = Corta(link, 300),
                DedupeKey = chave,
            });
            criadas++;
        }
        return criadas;
    }

    /// <summary>WhatsApp ao cliente: consentimento, teto de marketing, janela, coalescência e dedupe.</summary>
    private async Task<int> ClienteWhatsAppAsync(Guid tenantId, NotificationRule regra, IDomainEvent evento,
        ClienteMensagens? cliente, IReadOnlyList<MessageTemplate> templates, IReadOnlyDictionary<string, object?> vars,
        TenantSettings settings, string fusoId, bool reativo, CancellationToken ct)
    {
        if (cliente is null) return 0;

        var telefone = Telefone.Normalizar(cliente.Telefone);
        if (telefone is null)
        {
            _logger.LogInformation("Evento {EventKey}: cliente {ClienteId} sem telefone válido.", evento.EventKey, cliente.Id);
            return 0;
        }

        var textoPronto = RecipientResolver.Texto(evento, DomainEventKeys.TextoPronto);
        var template = Escolher(templates, TemplateChannel.WhatsApp, Audience.Customer);
        string corpo;
        if (!string.IsNullOrWhiteSpace(textoPronto))
        {
            corpo = textoPronto.Length > MessageTemplate.TamanhoMaximo
                ? textoPronto[..(MessageTemplate.TamanhoMaximo - 1)] + "…"
                : textoPronto;
        }
        else if (template is not null)
        {
            var r = _renderer.Render(template.Body, vars, FusoHorario.Obter(fusoId));
            if (r.TemAvisos)
                _logger.LogWarning("Template de {EventKey} com variável desconhecida: {Vars}", evento.EventKey, string.Join(", ", r.UnknownVariables));
            corpo = r.Text;
        }
        else
        {
            _logger.LogWarning("Evento {EventKey} sem modelo de WhatsApp para o cliente: nada enviado.", evento.EventKey);
            return 0;
        }
        if (string.IsNullOrWhiteSpace(corpo)) return 0;

        var mensagem = NovaMensagem(tenantId, regra, evento, telefone, corpo, cliente.Id);

        // Parâmetros do template da Meta, gravados AQUI porque é aqui que o dicionário de variáveis
        // ainda existe (ver o comentário de OutboxMessage.TemplateParamsJson): do corpo já
        // renderizado não há como extrair os valores de volta. Grava mesmo na linha que vai nascer
        // suprimida — é o mesmo custo e deixa a Fila mostrar o que SERIA enviado.
        // Só o canal do CLIENTE recebe isto: equipe e grupo saem pela uazapi, em texto livre, e a
        // Meta não tem template para eles.
        mensagem.TemplateParamsJson = ParametrosDaMeta.Json(evento.EventKey, vars, FusoHorario.Obter(fusoId));

        // O sufixo do botão de URL, pela mesma razão e no mesmo instante: ele vive nas VARIÁVEIS do
        // evento (o `os.link`), não no corpo renderizado, e depois daqui some. Sem ele os 10
        // templates com botão são recusados antes de sair da máquina.
        mensagem.TemplateButtonParam = ParametrosDaMeta.TokenDoBotao(evento.EventKey, vars);

        // 3) Consentimento (NOTIFICACOES §7 item 3): sem consentimento a linha nasce suprimida, para
        //    a Fila explicar o motivo — e o in-app da equipe segue normalmente.
        //    A regra em si está em `ConsentimentoDeWhatsApp` (via `ClienteMensagens.PodeReceber`):
        //    é a MESMA que o cartão do Radar aplica para decidir se promete "Match". Reescrevê-la
        //    aqui foi o que deixou a tela e o envio em desacordo.
        if (!cliente.PodeReceber(regra.IsMarketing, telefone))
        {
            return Suprimir(mensagem, regra.IsMarketing && cliente.TransacionalPermitido
                ? SuppressedReason.OptOut
                : SuppressedReason.NoConsent);
        }

        // Teto semanal de marketing (MSG-05 item 3) + aviso in-app para a Recepção.
        if (regra.IsMarketing
            && await _dedupe.EstourouMarketingAsync(tenantId, cliente.Id, settings.MarketingMaxPerCustomerPerWeek, DateTime.UtcNow, ct))
        {
            await AvisarRecepcaoDoLimiteAsync(tenantId, evento, cliente, ct);
            return Suprimir(mensagem, SuppressedReason.Limit);
        }

        var ignorarDedupe = Verdadeiro(evento, DomainEventKeys.IgnorarDedupe);
        if (!ignorarDedupe && await JaFoiAsync(tenantId, mensagem.DedupeKey, regra.DedupeWindowMinutes, ct))
            return Suprimir(mensagem, SuppressedReason.Dedupe);

        // Coalescência por OS: a mensagem anterior ainda Pending some e só a última sai.
        if (!ignorarDedupe)
            await _dedupe.CoalescerAsync(tenantId, evento.EventKey, evento.EntityType, evento.EntityId,
                cliente.Id, regra.CoalesceMinutes, DateTime.UtcNow, ct);

        mensagem.ScheduledFor = _janela.NextAllowedForChannel(DateTime.UtcNow, NotificationChannel.WhatsAppCustomer,
            regra.WindowKind, reativo, settings, fusoId);

        AplicarMidia(mensagem, evento);
        _db.OutboxMessages.Add(mensagem);
        return 1;
    }

    /// <summary>WhatsApp da equipe: só quem tem telefone e <c>NotifyByWhatsApp</c>.</summary>
    private async Task<int> EquipeWhatsAppAsync(Guid tenantId, NotificationRule regra, IDomainEvent evento,
        IReadOnlyList<RecipientResolver.Membro> equipe, IReadOnlyList<MessageTemplate> templates,
        MessagingSeedDefaults.EventoPadrao? padrao, IReadOnlyDictionary<string, object?> vars,
        TenantSettings settings, string fusoId, bool reativo, CancellationToken ct)
    {
        var corpo = TextoDeEquipe(templates, padrao, vars, fusoId, evento);
        if (string.IsNullOrWhiteSpace(corpo)) return 0;

        var quando = _janela.NextAllowedForChannel(DateTime.UtcNow, NotificationChannel.WhatsAppTeam,
            regra.WindowKind, reativo, settings, fusoId);

        var criadas = 0;
        foreach (var membro in equipe)
        {
            if (!membro.AceitaWhatsApp) continue;
            var telefone = Telefone.Normalizar(membro.Telefone);
            if (telefone is null) continue;

            var preferencia = await _destinatarios.PreferenciaAsync(tenantId, membro.Id, evento.EventKey, ct);
            if (preferencia is { WhatsApp: false }) continue;

            var mensagem = NovaMensagem(tenantId, regra, evento, telefone, corpo, customerId: null);
            if (await JaFoiAsync(tenantId, mensagem.DedupeKey, regra.DedupeWindowMinutes, ct))
            {
                Suprimir(mensagem, SuppressedReason.Dedupe);
                continue;
            }
            mensagem.ScheduledFor = quando;
            _db.OutboxMessages.Add(mensagem);
            criadas++;
        }
        return criadas;
    }

    /// <summary>Grupo da oficina: dados minimizados e agregação de 2 min por tipo de evento (MSG-09).</summary>
    private async Task<int> GrupoAsync(Guid tenantId, NotificationRule regra, IDomainEvent evento,
        IReadOnlyList<MessageTemplate> templates, MessagingSeedDefaults.EventoPadrao? padrao,
        IReadOnlyDictionary<string, object?> vars, TenantSettings settings, string fusoId, CancellationToken ct)
    {
        // O JID vem de três lugares, nesta ordem: o evento (caso raro, quando quem publica sabe o
        // grupo), a REGRA (um grupo diferente para um evento específico) e, por último, o GRUPO DA
        // OFICINA configurado em Integrações › WhatsApp. O terceiro é o que faz a configuração ser
        // em UM lugar: sem ele, ligar o grupo exigiria colar o mesmo JID nas 6 regras que têm texto
        // de grupo — e a sétima, quando alguém acrescentasse, nasceria muda.
        var jid = RecipientResolver.GrupoJid(regra, evento) ?? await GrupoDaOficinaAsync(tenantId, ct);
        if (jid is null)
        {
            _logger.LogDebug("Evento {EventKey} tem canal de grupo, mas o tenant não escolheu um JID.", evento.EventKey);
            return 0;
        }

        var corpo = TextoDeEquipe(templates, padrao, vars, fusoId, evento);
        if (string.IsNullOrWhiteSpace(corpo)) return 0;

        // Agregação: eventos iguais no mesmo grupo em 2 min viram uma mensagem só.
        var anterior = await _dedupe.GrupoParaAgregarAsync(tenantId, evento.EventKey, jid, DateTime.UtcNow, ct);
        if (anterior is not null)
        {
            anterior.Body = Corta($"{anterior.Body}\n{corpo}", MessageTemplate.TamanhoMaximo);
            return 0;
        }

        var mensagem = NovaMensagem(tenantId, regra, evento, jid, corpo, customerId: null);
        mensagem.ScheduledFor = _janela.NextAllowedForChannel(DateTime.UtcNow, NotificationChannel.WhatsAppGroup,
            regra.WindowKind, reactive: false, settings, fusoId);
        _db.OutboxMessages.Add(mensagem);
        return 1;
    }

    /// <summary>
    /// Grupo da oficina de Integrações › WhatsApp (<c>UazapiConfig.GrupoJid</c>). <c>null</c> sem o
    /// módulo de integrações, sem linha, com a linha desligada ou com o campo vazio — e aí nenhum
    /// evento de grupo sai, que é o comportamento certo: mandar para um grupo que a oficina não
    /// escolheu seria vazar movimento de OS em qualquer conversa.
    /// </summary>
    private async Task<string?> GrupoDaOficinaAsync(Guid tenantId, CancellationToken ct)
    {
        if (_integracoes is null) return null;

        var snap = await _integracoes.GetAsync<UazapiConfig, UazapiSecrets>(tenantId, IntegrationProviders.Uazapi, ct);
        if (snap is null || !snap.Enabled) return null;

        var jid = snap.Config.GrupoJid?.Trim();
        return string.IsNullOrWhiteSpace(jid) ? null : jid;
    }

    /// <summary>
    /// E-mail: a linha nasce <c>Pending</c>, aparece na Fila e o <c>OutboxWorker</c> ENVIA pelo
    /// <c>IEnviadorDeEmail</c> (SES).
    ///
    /// <para>
    /// Até 15/12/2026 não enviava: o worker excluía o canal nas duas consultas e a linha ficava
    /// "Aguardando" para sempre. O comentário aqui dizia "sem SMTP", e isso envelheceu — o SES já
    /// entrega recuperação de senha e convite de equipe pelo mesmo enviador. Sem provedor
    /// configurado a linha é SUPRIMIDA com o motivo escrito, nunca deixada pendente.
    /// </para>
    /// </summary>
    private async Task<int> EmailAsync(Guid tenantId, NotificationRule regra, IDomainEvent evento,
        IReadOnlyList<RecipientResolver.Membro> equipe, IReadOnlyList<MessageTemplate> templates,
        MessagingSeedDefaults.EventoPadrao? padrao, IReadOnlyDictionary<string, object?> vars, CancellationToken ct)
    {
        var template = Escolher(templates, TemplateChannel.Email, Audience.Team)
                       ?? Escolher(templates, TemplateChannel.InApp, Audience.Team);
        if (template is null) return 0;

        var corpo = _renderer.Render(template.Body, vars).Text;
        if (string.IsNullOrWhiteSpace(corpo)) return 0;

        var emails = equipe.Select(m => m.Id).ToList();
        var destinos = await _db.AppUsers.IgnoreQueryFilters()
            .Where(u => u.TenantId == tenantId && emails.Contains(u.Id) && u.Email != "")
            .Select(u => u.Email)
            .ToListAsync(ct);

        var criadas = 0;
        foreach (var destino in destinos.Distinct())
        {
            var mensagem = NovaMensagem(tenantId, regra, evento, destino, corpo, customerId: null);
            mensagem.Channel = OutboxChannel.Email;
            if (await JaFoiAsync(tenantId, mensagem.DedupeKey, regra.DedupeWindowMinutes, ct)) continue;
            _db.OutboxMessages.Add(mensagem);
            criadas++;
        }
        return criadas;
    }

    // ───────────────────────── apoio ─────────────────────────

    /// <summary>
    /// Regra do tenant; se a tabela ainda não foi semeada, usa o padrão do catálogo EM MEMÓRIA, para
    /// um evento não ser perdido só porque o seed não rodou.
    /// </summary>
    private async Task<NotificationRule?> RegraAsync(Guid tenantId, string eventKey, CancellationToken ct)
    {
        var regra = await _db.NotificationRules.IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.EventKey == eventKey, ct);
        if (regra is not null) return regra;

        var padrao = MessagingSeedDefaults.Buscar(eventKey);
        return padrao is null ? null : MessagingSeedDefaults.NovaRegra(tenantId, padrao);
    }

    private Task<List<MessageTemplate>> TemplatesAsync(Guid tenantId, string eventKey, CancellationToken ct) =>
        _db.MessageTemplates.IgnoreQueryFilters()
            .Where(t => t.TenantId == tenantId && t.EventKey == eventKey)
            .ToListAsync(ct);

    private static MessageTemplate? Escolher(IReadOnlyList<MessageTemplate> templates, TemplateChannel canal, Audience audiencia) =>
        templates.FirstOrDefault(t => t.Channel == canal && t.Audience == audiencia);

    /// <summary>
    /// Texto para equipe e grupo: usa o modelo de WhatsApp/Equipe (o do grupo, já minimizado) e, na
    /// falta dele, o título + corpo do sino.
    /// </summary>
    private string TextoDeEquipe(IReadOnlyList<MessageTemplate> templates, MessagingSeedDefaults.EventoPadrao? padrao,
        IReadOnlyDictionary<string, object?> vars, string fusoId, IDomainEvent evento)
    {
        var fuso = FusoHorario.Obter(fusoId);
        var proprio = Escolher(templates, TemplateChannel.WhatsApp, Audience.Team);
        if (proprio is not null) return _renderer.Render(proprio.Body, vars, fuso).Text;

        var sino = Escolher(templates, TemplateChannel.InApp, Audience.Team);
        if (sino is null) return RecipientResolver.Texto(evento, DomainEventKeys.TextoPronto) ?? string.Empty;

        var titulo = sino.Subject is { Length: > 0 } s ? _renderer.Render(s, vars, fuso).Text : padrao?.Rotulo ?? string.Empty;
        var corpo = _renderer.Render(sino.Body, vars, fuso).Text;
        return string.IsNullOrEmpty(titulo) ? corpo : $"*{titulo}*\n{corpo}";
    }

    private OutboxMessage NovaMensagem(Guid tenantId, NotificationRule regra, IDomainEvent evento,
        string destino, string corpo, Guid? customerId)
    {
        var canal = Telefone.EhGrupo(destino) ? nameof(NotificationChannel.WhatsAppGroup)
            : customerId is not null ? nameof(NotificationChannel.WhatsAppCustomer)
            : nameof(NotificationChannel.WhatsAppTeam);

        return new OutboxMessage
        {
            TenantId = tenantId,
            Channel = OutboxChannel.WhatsAppText,
            Destination = destino,
            Body = Corta(corpo, MessageTemplate.TamanhoMaximo),
            EventKey = evento.EventKey,
            EntityType = evento.EntityType,
            EntityId = evento.EntityId,
            CustomerId = customerId,
            IsMarketing = regra.IsMarketing,
            DedupeKey = DedupePolicy.Chave(tenantId, evento.EventKey, evento.EntityType, evento.EntityId, destino, canal),
            ScheduledFor = DateTime.UtcNow,
            Status = OutboxStatus.Pending,
            CreatedByUserId = evento.ActorId,
            IdempotencyKey = RecipientResolver.Texto(evento, DomainEventKeys.IdempotencyKey),
        };
    }

    private static void AplicarMidia(OutboxMessage mensagem, IDomainEvent evento)
    {
        var url = RecipientResolver.Texto(evento, DomainEventKeys.MidiaUrl);
        if (string.IsNullOrWhiteSpace(url)) return;
        mensagem.Channel = OutboxChannel.WhatsAppMedia;
        mensagem.MediaUrl = url;
        mensagem.MediaType = RecipientResolver.Texto(evento, DomainEventKeys.MidiaTipo) ?? "image";
        mensagem.MediaName = RecipientResolver.Texto(evento, DomainEventKeys.MidiaNome);
    }

    /// <summary>Grava a linha já suprimida: a Fila precisa mostrar o que NÃO saiu e por quê.</summary>
    private int Suprimir(OutboxMessage mensagem, SuppressedReason motivo)
    {
        mensagem.Status = OutboxStatus.Suppressed;
        mensagem.SuppressedReason = motivo;
        _db.OutboxMessages.Add(mensagem);
        return 0;
    }

    private async Task<bool> JaFoiAsync(Guid tenantId, string dedupeKey, int? janela, CancellationToken ct)
    {
        if (janela == 0) return false;
        if (!_chavesDoEscopo.Add(dedupeKey)) return true;
        return await _dedupe.JaFoiAsync(tenantId, dedupeKey, janela, DateTime.UtcNow, ct);
    }

    /// <summary>Teto de marketing estourado: a Recepção fica sabendo pelo sino (NOTIFICACOES §5 item 3).</summary>
    private async Task AvisarRecepcaoDoLimiteAsync(Guid tenantId, IDomainEvent evento, ClienteMensagens cliente, CancellationToken ct)
    {
        var recepcao = await _db.AppUsers.IgnoreQueryFilters()
            .Where(u => u.TenantId == tenantId && u.IsActive && u.Role == UserRole.Receptionist)
            .Select(u => u.Id)
            .ToListAsync(ct);

        foreach (var userId in recepcao)
        {
            var chave = DedupePolicy.Chave(tenantId, "messaging.limit", "Customer", cliente.Id,
                userId.ToString(), nameof(NotificationChannel.InApp));
            if (await _db.Notifications.IgnoreQueryFilters()
                    .AnyAsync(n => n.TenantId == tenantId && n.UserId == userId && n.DedupeKey == chave && n.ReadAt == null, ct))
                continue;

            _db.Notifications.Add(new Notification
            {
                TenantId = tenantId,
                UserId = userId,
                EventKey = "messaging.limit",
                Title = "Limite de mensagens atingido",
                Body = $"{cliente.PrimeiroNome} já recebeu o máximo de mensagens de marketing desta semana. " +
                       $"O aviso de {evento.EventKey} não foi enviado.",
                Severity = NotificationSeverity.Warning,
                EntityType = "Customer",
                EntityId = cliente.Id,
                Link = $"/clientes/{cliente.Id}",
                DedupeKey = chave,
            });
        }
    }

    /// <summary>Variáveis do evento + as da oficina + as do cliente + <c>{{link.optout}}</c>.</summary>
    private Dictionary<string, object?> MontarVariaveis(IDomainEvent evento, Tenant? tenant, ClienteMensagens? cliente, string? linkDaAgenda)
    {
        var baseUrl = (_cfg["App:BaseUrl"] ?? string.Empty).TrimEnd('/');
        var vars = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["oficina.nome"] = tenant?.NomeExibicao ?? "a oficina",
            ["oficina.telefone"] = Telefone.Formatar(tenant?.Phone),
            ["oficina.endereco"] = Endereco(tenant),
            ["oficina.horario"] = "em horário comercial",
            // Vazio quando a oficina não publicou link: o bloco {{#link.agenda}}…{{/link.agenda}}
            // do template leva a frase inteira embora. Antes isto era SEMPRE "/p/agenda", uma rota
            // que nunca existiu — todo cliente do aviso de revisão recebia um link quebrado.
            ["link.agenda"] = linkDaAgenda ?? string.Empty,
        };

        if (cliente is not null)
        {
            vars["cliente.nome"] = cliente.Nome;
            vars["cliente.primeiroNome"] = cliente.PrimeiroNome;
            vars["link.optout"] = $"{baseUrl}/p/optout/{_tokens.Create(PublicLinkScopes.OptOut, cliente.Id, cliente.PublicTokenVersion)}";
        }

        // O evento manda: o módulo dono sabe o número da OS, o total e a previsão melhor que nós.
        foreach (var (chave, valor) in evento.Variables)
            vars[chave] = valor;

        return vars;
    }

    /// <summary>Nome da variável do link de agendamento, para não escrever a string em dois lugares.</summary>
    private const string VariavelDaAgenda = "link.agenda";

    /// <summary>
    /// Algum texto deste evento cita <c>{{link.agenda}}</c>? Olha o template salvo da oficina E o
    /// padrão do sistema, porque o padrão é o que vale quando ela nunca editou. Só isso decide se
    /// vale ir ao banco buscar a configuração do link.
    /// </summary>
    private static bool CitaAgenda(IReadOnlyList<MessageTemplate> templates, MessagingSeedDefaults.EventoPadrao? padrao)
    {
        foreach (var t in templates)
            if (t.Body.Contains(VariavelDaAgenda, StringComparison.Ordinal)) return true;

        foreach (var t in padrao?.Templates ?? [])
            if (t.Corpo.Contains(VariavelDaAgenda, StringComparison.Ordinal)) return true;

        return false;
    }

    /// <summary>
    /// O link público de agendamento da oficina (AGE-06), ou <c>null</c> quando não há um para
    /// mandar: configuração inexistente, link desligado ou sem serviço/categoria escolhidos.
    ///
    /// Lê a tabela em vez de chamar o <c>IPublicBookingSettingsService</c> de propósito: aqui não se
    /// cria linha nenhuma (o despachante roda dentro da transação da mutação, e um evento de
    /// manutenção não é hora de inventar configuração de agenda). O token é assinado igual ao do
    /// serviço — mesmo escopo, mesmo id, mesma versão —, então "gerar outro link" invalida este
    /// também.
    /// </summary>
    private async Task<string?> LinkDeAgendamentoAsync(Guid tenantId, CancellationToken ct)
    {
        var config = await _db.PublicBookingSettings.IgnoreQueryFilters()
            .Where(s => s.TenantId == tenantId && s.Enabled)
            .Select(s => new { s.Id, s.PublicTokenVersion, s.AllowedServiceIds, s.AllowedVehicleCategories })
            .FirstOrDefaultAsync(ct);

        if (config is null || config.AllowedServiceIds.Length == 0 || config.AllowedVehicleCategories.Length == 0)
            return null;

        var baseUrl = (_cfg["App:BaseUrl"] ?? string.Empty).TrimEnd('/');
        return $"{baseUrl}/p/agendar/{_tokens.Create(PublicBookingSettings.EscopoDoLink, config.Id, config.PublicTokenVersion)}";
    }

    private static string Endereco(Tenant? t)
    {
        if (t is null) return string.Empty;
        var partes = new[]
        {
            string.Join(", ", new[] { t.Street, t.Number }.Where(p => !string.IsNullOrWhiteSpace(p))),
            t.District,
            string.Join("/", new[] { t.City, t.State }.Where(p => !string.IsNullOrWhiteSpace(p))),
        };
        return string.Join(" — ", partes.Where(p => !string.IsNullOrWhiteSpace(p)));
    }

    private static string Link(IDomainEvent evento) =>
        RecipientResolver.Texto(evento, DomainEventKeys.Link) is { Length: > 0 } l ? l : "/";

    private static bool Verdadeiro(IDomainEvent evento, string chave) =>
        evento.Variables.TryGetValue(chave, out var v) && TemplateRenderer.EhVerdadeiro(v);

    private static string Corta(string texto, int max) =>
        texto.Length <= max ? texto : texto[..(max - 1)].TrimEnd() + "…";
}

/// <summary>
/// A ORDEM dos parâmetros <c>{{1}}…{{n}}</c> de cada template <c>koryumm_*</c> da Cloud API
/// (<c>docs/meta-templates.md</c> §5) e o saneamento que a Meta exige.
///
/// <para>
/// Por que um mapa escrito à mão: na Meta o corpo é FIXO e aprovado, e o envio manda só a lista de
/// valores. Quem decide qual valor é o <c>{{3}}</c> de <c>quote.sent</c> é o template aprovado, não
/// o texto que a oficina editou na tela de Modelos. Então esta ordem é contrato, igual ao nome do
/// template em <c>TemplatesDaMeta</c> — e as duas listas se conferem no teste
/// (<c>ParametrosDaMetaTests</c>): se uma crescer sem a outra, o teste quebra antes de a Meta recusar.
/// </para>
///
/// <para>
/// Os valores saem de <see cref="TemplateRenderer.Formatar"/>, o MESMO formatador do corpo, para o
/// que a Meta monta do lado dela ser idêntico ao <c>OutboxMessage.Body</c> que fica no histórico
/// (<c>R$ 1.289,90</c>, <c>06/12/2026</c>, hora no fuso do tenant).
/// </para>
/// </summary>
public static class ParametrosDaMeta
{
    /// <summary>
    /// O que entra no lugar de um valor vazio ou nulo.
    ///
    /// <para>
    /// A Meta RECUSA o envio INTEIRO quando um parâmetro vem vazio — e um aviso que não sai é pior
    /// que um aviso com um traço no lugar do dado que a oficina não preencheu. Escolhido o travessão
    /// e não "não informado" porque o parâmetro cai no meio da frase do template aprovado
    /// (<c>"Total: {{4}} · 🕐 retirada: {{5}}"</c>), onde "Total: —" se lê e "Total: não informado"
    /// fica uma frase torta que ninguém escreveria. Quem precisa saber que faltou dado é a oficina,
    /// pela Fila, não o cliente.
    /// </para>
    /// </summary>
    public const string ValorAusente = "—";

    /// <summary>
    /// Teto de um parâmetro. 800 é o maior valor livre do catálogo (o texto digitado de
    /// <c>service_order.manual_message</c>, <c>docs/meta-templates.md</c> §5) e deixa folga no
    /// limite de 1024 do corpo da Meta.
    /// </summary>
    public const int TamanhoMaximoDoValor = 800;

    private static readonly JsonSerializerOptions OpcoesDeJson = new()
    {
        // Sem escapar acentos: a coluna é lida por gente quando alguém for entender, meses depois,
        // o que o cliente recebeu. "ç" não ajuda ninguém.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// <c>eventKey</c> → nomes das variáveis na ordem de <c>{{1}}…{{n}}</c>. São 28 eventos, os
    /// mesmos de <c>TemplatesDaMeta.Todos</c>.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string[]> PorEvento =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["appointment.created"] =
                ["cliente.primeiroNome", "agendamento.data", "agendamento.hora", "agendamento.servico",
                 "veiculo.modelo", "oficina.nome", "oficina.endereco"],
            ["appointment.reminder_24h"] =
                ["agendamento.data", "agendamento.hora", "veiculo.modelo", "oficina.nome"],
            ["appointment.rescheduled_or_cancelled"] =
                ["cliente.primeiroNome", "agendamento.acao", "agendamento.data", "agendamento.hora"],

            ["customer.birthday"] = ["cliente.primeiroNome", "oficina.nome"],
            ["customer.tier_up"] = ["cliente.primeiroNome", "nivel.para", "oficina.nome"],
            ["customer.vip_granted"] = ["cliente.primeiroNome", "vip.nome", "oficina.nome"],
            ["maintenance.due"] =
                ["cliente.primeiroNome", "veiculo.modelo", "veiculo.placa", "manutencao.item", "manutencao.previsao"],

            ["payment.pending"] =
                ["cliente.primeiroNome", "os.numero", "pagamento.valor", "parcela.vencimento", "pagamento.pix"],
            ["payment.received"] =
                ["pagamento.valor", "pagamento.forma", "os.numero", "cliente.primeiroNome"],
            ["post_delivery.follow_up"] = ["cliente.primeiroNome", "veiculo.modelo"],

            ["quote.additional_authorization"] =
                ["cliente.primeiroNome", "veiculo.modelo", "orcamento.itemExtra", "orcamento.itemExtraValor"],
            ["quote.approved"] =
                ["cliente.primeiroNome", "os.numero", "veiculo.modelo", "os.previsao"],
            ["quote.reminder"] = ["cliente.primeiroNome", "veiculo.modelo"],
            // A lista item por item (`orcamento.itens`) NÃO entra: é multilinha e pode vir vazia, e a
            // Meta proíbe as duas coisas em parâmetro. No canal Meta a itemização vive no PDF do
            // cabeçalho e o corpo diz só QUANTOS itens são (docs/meta-templates.md §7.1).
            ["quote.sent"] =
                ["cliente.primeiroNome", "veiculo.modelo", "os.numero", "orcamento.itensTotal",
                 "orcamento.total", "orcamento.validade"],

            ["radar.matched"] = ["cliente.primeiroNome", "veiculo.modelo", "oficina.nome", "radar.sinal"],
            ["receivable.overdue"] =
                ["cliente.primeiroNome", "parcela.valor", "os.numero", "parcela.vencimento", "pagamento.pix"],

            ["service_order.cancelled"] = ["cliente.primeiroNome", "os.numero", "veiculo.modelo"],
            ["service_order.checked_in"] =
                ["cliente.primeiroNome", "veiculo.modelo", "veiculo.placa", "oficina.nome", "os.numero"],
            ["service_order.checkin_photos"] = ["cliente.primeiroNome", "veiculo.modelo", "os.numero"],
            ["service_order.delivered"] = ["cliente.primeiroNome", "veiculo.modelo"],
            ["service_order.eta_changed"] = ["cliente.primeiroNome", "veiculo.modelo", "os.previsao"],
            ["service_order.in_progress"] =
                ["cliente.primeiroNome", "veiculo.modelo", "os.numero", "os.previsao"],
            // {{5}} é o texto DIGITADO pela recepção, que viaja na chave reservada `_texto` e não em
            // variável de template — é o único parâmetro do catálogo que não é dado do sistema.
            ["service_order.manual_message"] =
                ["cliente.primeiroNome", "oficina.nome", "veiculo.modelo", "os.numero", DomainEventKeys.TextoPronto],
            ["service_order.ready"] =
                ["cliente.primeiroNome", "veiculo.modelo", "veiculo.placa", "os.total", "oficina.horario"],
            ["service_order.ready_not_collected"] =
                ["cliente.primeiroNome", "veiculo.modelo", "os.prontoEm", "oficina.nome"],
            ["service_order.waiting_parts"] = ["cliente.primeiroNome", "veiculo.modelo", "os.previsao"],

            ["survey.sent"] = ["cliente.primeiroNome", "oficina.nome"],
            ["warranty.expiring"] =
                ["cliente.primeiroNome", "garantia.descricao", "veiculo.modelo", "garantia.fim"],
        };

    /// <summary>
    /// Segunda chance de uma variável que o template da Meta pede e o evento ainda não publica.
    /// Hoje só <c>radar.sinal</c>: o evento <c>radar.matched</c> manda <c>radar.sugestao</c>, a frase
    /// inteira editada por uma pessoa (docs/meta-templates.md §7.2 — a prévia do Radar ainda vai
    /// mudar). Sem este desvio o cliente receberia "apareceu um ponto de atenção: —".
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> Alternativas =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["radar.sinal"] = "radar.sugestao",
        };

    /// <summary>Nomes das variáveis do evento, na ordem do template; <c>null</c> se o evento não tem template.</summary>
    public static IReadOnlyList<string>? Nomes(string? eventKey) =>
        eventKey is not null && PorEvento.TryGetValue(eventKey, out var nomes) ? nomes : null;

    /// <summary>Eventos cobertos — serve a conferência contra <c>TemplatesDaMeta</c> no teste.</summary>
    public static IEnumerable<string> Eventos => PorEvento.Keys;

    /// <summary>
    /// Os valores para <c>OutboxMessage.TemplateParamsJson</c>, já saneados e na ordem do template.
    /// <c>null</c> quando o evento não tem template da Meta — e aí a linha nasce sem parâmetro, que é
    /// o sinal usado pelo roteador para NÃO tentar a Meta com esta mensagem.
    /// </summary>
    public static string? Json(string eventKey, IReadOnlyDictionary<string, object?> vars, TimeZoneInfo? fuso)
    {
        var nomes = Nomes(eventKey);
        if (nomes is null) return null;

        var valores = new string[nomes.Count];
        for (var i = 0; i < nomes.Count; i++) valores[i] = Valor(vars, nomes[i], fuso);
        return JsonSerializer.Serialize(valores, OpcoesDeJson);
    }

    /// <summary>
    /// As variáveis que guardam o LINK PÚBLICO, na ordem em que se procura. São três porque os
    /// eventos as nomeiam conforme o que o link abre: a OS, o orçamento ou a pesquisa.
    /// </summary>
    private static readonly string[] VariaveisDeLink = ["os.link", "orcamento.link", "pesquisa.link"];

    /// <summary>
    /// O sufixo do botão de URL: o TOKEN do link público, não a URL.
    ///
    /// <para>
    /// Os templates aprovados trazem o botão como <c>https://…/p/os/{{1}}</c> — endereço fixo mais
    /// uma variável. A Meta CONCATENA, então mandar a URL inteira produziria
    /// <c>…/p/os/https://…</c>. O que vai é só o token.
    /// </para>
    ///
    /// <para>
    /// O TOKEN É O SEGMENTO DEPOIS DE <c>/p/{escopo}/</c>, e não o último do caminho. A diferença
    /// custou a aprovação de um orçamento em 15/12/2026: o link do orçamento é
    /// <c>…/p/os/{token}/orcamento</c>, cujo último segmento é a palavra <c>orcamento</c>. O botão
    /// chegava ao cliente apontando para <c>…/p/orcamento/orcamento</c>, ele tocava e não ia a
    /// lugar nenhum — e do lado da oficina o orçamento seguia "Enviado", sem sinal de erro nenhum.
    /// </para>
    ///
    /// <para>
    /// Devolve <c>null</c> quando o template do evento não tem botão de URL ou quando o evento não
    /// trouxe link. Nesse segundo caso o envio pela Meta é recusado de propósito, por
    /// <c>MetaWhatsAppSender.Impedimento</c>, e a mensagem sai pela uazapi — que manda o link no
    /// corpo e não precisa de botão.
    /// </para>
    /// </summary>
    public static string? TokenDoBotao(string eventKey, IReadOnlyDictionary<string, object?> vars)
    {
        var template = TemplatesDaMeta.PorEventKey(eventKey);
        if (template?.TemBotaoUrl != true) return null;

        foreach (var nome in VariaveisDeLink)
        {
            if (!vars.TryGetValue(nome, out var bruto)) continue;
            var link = bruto?.ToString();
            if (string.IsNullOrWhiteSpace(link)) continue;

            var token = TokenDoLink(link);
            if (!string.IsNullOrWhiteSpace(token)) return token;
        }

        return null;
    }

    /// <summary>
    /// O token de um link público: o segmento logo depois de <c>/p/{escopo}/</c>.
    ///
    /// <para>
    /// <c>Split</c> e não <c>Uri</c>: o valor pode vir relativo em teste e em ambiente sem host
    /// configurado, e <c>new Uri(…)</c> estoura nesse caso.
    /// </para>
    /// </summary>
    internal static string? TokenDoLink(string link)
    {
        var partes = link.Split('?')[0].Split('#')[0].TrimEnd('/').Split('/');

        for (var i = 0; i < partes.Length - 2; i++)
        {
            if (!string.Equals(partes[i], "p", StringComparison.Ordinal)) continue;

            // partes[i+1] é o escopo (`os`, `pesquisa`, `orcamento`); o token vem logo depois, e o
            // que houver DEPOIS dele é rota interna do front, não faz parte do token.
            var token = partes[i + 2].Trim();
            return string.IsNullOrWhiteSpace(token) || token.Contains(':') ? null : token;
        }

        return null;
    }

    /// <summary>
    /// Lê de volta o que <see cref="Json"/> gravou. Lista vazia quando a coluna está nula ou com
    /// conteúdo inválido: quem envia decide o que fazer com isso, e nenhuma linha antiga estoura
    /// exceção dentro do worker.
    /// </summary>
    public static IReadOnlyList<string> Ler(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<string[]>(json, OpcoesDeJson) ?? []; }
        catch (JsonException) { return []; }
    }

    /// <summary>
    /// Deixa um valor aceitável para a Meta: sem vazio, sem quebra de linha, sem tabulação, sem
    /// sequência de espaços (ela recusa 4 seguidos) e dentro do teto. É a diferença entre a mensagem
    /// sair e a Meta devolver erro para a mensagem inteira.
    /// </summary>
    public static string Sanear(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return ValorAusente;

        var sb = new StringBuilder(valor.Length);
        foreach (var c in valor)
        {
            // \n, \r, \t e qualquer controle viram espaço; espaços repetidos colapsam em um só.
            var ch = char.IsControl(c) || char.IsWhiteSpace(c) ? ' ' : c;
            if (ch == ' ' && (sb.Length == 0 || sb[^1] == ' ')) continue;
            sb.Append(ch);
        }

        var texto = sb.ToString().TrimEnd();
        if (texto.Length == 0) return ValorAusente;
        return texto.Length <= TamanhoMaximoDoValor
            ? texto
            : texto[..(TamanhoMaximoDoValor - 1)].TrimEnd() + "…";
    }

    private static string Valor(IReadOnlyDictionary<string, object?> vars, string nome, TimeZoneInfo? fuso)
    {
        var bruto = Buscar(vars, nome);
        if (bruto is null && Alternativas.TryGetValue(nome, out var alternativa))
            bruto = Buscar(vars, alternativa);

        return Sanear(TemplateRenderer.Formatar(bruto, fuso));
    }

    /// <summary>Valor da variável, ou <c>null</c> quando ela não existe ou está vazia.</summary>
    private static object? Buscar(IReadOnlyDictionary<string, object?> vars, string nome)
    {
        if (!vars.TryGetValue(nome, out var valor) || valor is null) return null;
        return valor is string s && string.IsNullOrWhiteSpace(s) ? null : valor;
    }
}
