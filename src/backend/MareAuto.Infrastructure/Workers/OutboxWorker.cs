using System.Collections.Concurrent;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Messaging;
using MareAuto.Infrastructure.Services.Meta;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Workers;

/// <summary>
/// O ÚNICO lugar que envia WhatsApp (MSG-06; NOTIFICACOES §7). Tick de 15 s; por tenant: pesca até 50
/// linhas <c>Pending</c>/<c>Retry</c> com <c>ScheduledFor &lt;= agora</c>, pergunta ao
/// <see cref="RoteadorDeWhatsApp"/> por onde cada uma sai, reserva (<c>Sending</c> +
/// <c>Attempts+1</c>, uma por instância), confere o provedor escolhido, reconfere o opt-out, e
/// envia com pausa de 2–4 s e teto de 20/min — isso reduz o risco de o número ser bloqueado, que é o
/// maior risco operacional do produto.
///
/// <para>
/// São DOIS provedores desde a entrada da Cloud API: mensagem de cliente vai por template aprovado
/// na Meta quando a oficina a configurou, e grupo/equipe continuam na uazapi. O worker não escolhe
/// nada disso — ele pergunta ao roteador e obedece, inclusive quando a resposta é "não há por onde:
/// suprima com este motivo".
/// </para>
///
/// Retry em 1, 5 e 30 min; na 3ª falha a linha vira <c>Failed</c> e publica
/// <c>integration.send_failed</c> (agregado em 30 min pelo dedupe da regra). <c>4xx</c> que não é 429
/// não repete: quem repete um "número inválido" só queima a instância.
/// </summary>
public sealed class OutboxWorker : BackgroundService
{
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan AtrasoInicial = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan CacheDeStatus = TimeSpan.FromSeconds(60);

    /// <summary>Teto por minuto, por instância da uazapi (NOTIFICACOES §5 item 7).</summary>
    public const int MaxPorMinuto = 20;
    public const int TamanhoDoLote = 50;

    /// <summary>Pausa aleatória entre envios: parecer humano é parte do antibloqueio.</summary>
    public static readonly TimeSpan PausaMinima = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan PausaMaxima = TimeSpan.FromSeconds(4);

    /// <summary>Sessão fora do ar por mais que isto → avisa o dono (<c>integration.session_down</c>).</summary>
    public static readonly TimeSpan ToleranciaDeSessaoFora = TimeSpan.FromMinutes(30);

    private readonly IServiceScopeFactory _scopes;
    private readonly IConfiguration _cfg;
    private readonly ILogger<OutboxWorker> _log;

    /// <summary>
    /// Status em cache por (tenant, provedor) — não consultar o provedor 50 vezes por lote. A chave
    /// ganhou o provedor porque agora são dois: a sessão da uazapi pode estar fora e a Meta de pé,
    /// e nesse caso a mensagem do cliente tem de sair.
    /// </summary>
    private readonly ConcurrentDictionary<(Guid Tenant, string Provedor), (WhatsAppStatus Status, DateTime Em)> _status = new();

    /// <summary>Desde quando este provedor está fora, por tenant — base da tolerância de 30 min.</summary>
    private readonly ConcurrentDictionary<(Guid Tenant, string Provedor), DateTime> _foraDesde = new();

    /// <summary>
    /// Horário dos últimos envios por (tenant, provedor), para o teto de 20/min. Por provedor porque
    /// o teto existe para não queimar a INSTÂNCIA da uazapi; a Meta tem limite próprio, muito maior,
    /// e não faz sentido uma fila consumir a vaga da outra.
    /// </summary>
    private readonly ConcurrentDictionary<(Guid Tenant, string Provedor), Queue<DateTime>> _envios = new();

    private readonly Random _aleatorio = Random.Shared;

    public OutboxWorker(IServiceScopeFactory scopes, IConfiguration cfg, ILogger<OutboxWorker> log)
    {
        _scopes = scopes;
        _cfg = cfg;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_cfg.GetValue("Workers:Enabled", true))
        {
            _log.LogInformation("OutboxWorker desligado (Workers:Enabled=false).");
            return;
        }

        try { await Task.Delay(AtrasoInicial, stoppingToken); }
        catch (OperationCanceledException) { return; }

        using var timer = new PeriodicTimer(Tick);
        do
        {
            try { await RodarTickAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { _log.LogError(ex, "Falha no tick do OutboxWorker."); }
        }
        while (await AguardarAsync(timer, stoppingToken));
    }

    private static async Task<bool> AguardarAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try { return await timer.WaitForNextTickAsync(ct); }
        catch (OperationCanceledException) { return false; }
    }

    private async Task RodarTickAsync(CancellationToken ct)
    {
        List<Guid> tenants;
        using (var scope = _scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var agora = DateTime.UtcNow;
            // Só tenants que têm algo para enviar: tick barato quando a fila está vazia.
            tenants = await db.OutboxMessages.IgnoreQueryFilters()
                .Where(m => (m.Status == OutboxStatus.Pending || m.Status == OutboxStatus.Retry)
                            && m.ScheduledFor <= agora
                            && (m.NextAttemptAt == null || m.NextAttemptAt <= agora))
                .Select(m => m.TenantId)
                .Distinct()
                .ToListAsync(ct);
        }

        foreach (var tenantId in tenants)
        {
            ct.ThrowIfCancellationRequested();
            await ProcessarTenantAsync(tenantId, ct);
        }
    }

    /// <summary>Um escopo por tenant: <c>CurrentTenant</c> recortado, como o SchedulerWorker faz.</summary>
    public async Task ProcessarTenantAsync(Guid tenantId, CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<CurrentTenant>().Definir(tenantId);

        var db = sp.GetRequiredService<AppDbContext>();
        var uow = sp.GetRequiredService<IUnitOfWork>();
        var lookup = sp.GetRequiredService<IMessagingLookup>();

        // E-MAIL PRIMEIRO, e de propósito ANTES do early return abaixo.
        //
        // As linhas de e-mail são de `integration.session_down` e `integration.ai_unavailable`:
        // avisos de que a INTEGRAÇÃO caiu. Avisar que o WhatsApp parou usando o WhatsApp é a
        // definição de aviso inútil, e amarrar o envio à existência de um `IWhatsAppSender` faria
        // justamente isso — o aviso sumiria exatamente quando é necessário.
        await ProcessarEmailsAsync(sp, db, tenantId, ct);

        var enviadores = sp.GetServices<IWhatsAppSender>().ToList();
        if (enviadores.Count == 0)
        {
            _log.LogDebug("Nenhum IWhatsAppSender registrado (módulo integracoes ausente): fila do tenant {TenantId} intacta.", tenantId);
            return;
        }

        // O roteador vem do contêiner quando alguém o registrou; senão é montado aqui com o que o
        // contêiner tem. Assim o worker não depende de uma linha de registro para funcionar.
        var roteador = sp.GetService<RoteadorDeWhatsApp>()
                       ?? new RoteadorDeWhatsApp(
                           enviadores,
                           sp.GetRequiredService<ILoggerFactory>().CreateLogger<RoteadorDeWhatsApp>(),
                           sp.GetService<IIntegrationSettingsReader>(),
                           sp.GetService<ConfiguracaoDaMeta>());

        foreach (var candidato in await CandidatosAsync(db, tenantId, ct))
        {
            ct.ThrowIfCancellationRequested();

            var rota = roteador.Escolher(tenantId, candidato.Destination, candidato.CustomerId,
                candidato.EventKey, candidato.TemplateParamsJson);

            // Ninguém atende este canal: a linha morre com o motivo escrito, em vez de ser tentada
            // num provedor que vai recusar (grupo na Meta é erro garantido).
            if (rota.Enviador is null)
            {
                if (await SuprimirAsync(db, candidato.Id, rota.Motivo, ct))
                    _log.LogWarning("Mensagem {Id} ({EventKey}) suprimida: {Motivo}", candidato.Id, candidato.EventKey, rota.Motivo);
                continue;
            }

            var enviador = rota.Enviador;
            var status = await StatusAsync(enviador, tenantId, ct);
            if (!status.Connected)
            {
                // A linha FICA Pending: ninguém perde mensagem e nenhuma tentativa é gasta.
                await TratarProvedorForaAsync(db, uow, tenantId, enviador, status, ct);
                continue;
            }
            _foraDesde.TryRemove((tenantId, enviador.Provedor), out _);

            if (!await ReservarAsync(db, candidato.Id, ct)) continue; // outra instância pegou esta linha

            var mensagem = await db.OutboxMessages.IgnoreQueryFilters().FirstOrDefaultAsync(m => m.Id == candidato.Id, ct);
            if (mensagem is null) continue;

            await AguardarVagaAsync(tenantId, enviador.Provedor, ct);
            await EnviarAsync(db, uow, lookup, roteador, rota, mensagem, ct);
            await PausarAsync(ct);
        }
    }

    // ───────────────────────── e-mail ─────────────────────────

    /// <summary>
    /// As linhas de <see cref="OutboxChannel.Email"/>, que ficavam <c>Pending</c> PARA SEMPRE.
    ///
    /// <para>
    /// O despachante criava a linha e as duas consultas do worker a excluíam — um canal que nasce
    /// e nunca é atendido. O comentário do despachante dizia "sem SMTP", e isso ficou velho: o SES
    /// está no ar desde a virada para a AWS e já entrega recuperação de senha e convite de equipe
    /// por <c>EntregaDeAcessoPorEmail</c>, que usa o mesmo <see cref="IEnviadorDeEmail"/>.
    /// </para>
    ///
    /// <para>
    /// Sem o provedor configurado a linha é SUPRIMIDA com o motivo escrito, e não deixada pendente:
    /// "aguardando" para sempre é mentira na tela da Fila. O Sino continua recebendo o mesmo aviso,
    /// então ninguém fica sem saber.
    /// </para>
    /// </summary>
    private async Task ProcessarEmailsAsync(IServiceProvider sp, AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var agora = DateTime.UtcNow;
        var pendentes = await db.OutboxMessages.IgnoreQueryFilters()
            .Where(m => m.TenantId == tenantId
                        && m.Channel == OutboxChannel.Email
                        && (m.Status == OutboxStatus.Pending || m.Status == OutboxStatus.Retry)
                        && m.ScheduledFor <= agora
                        && (m.NextAttemptAt == null || m.NextAttemptAt <= agora))
            .OrderBy(m => m.ScheduledFor)
            .Take(TamanhoDoLote)
            .ToListAsync(ct);

        if (pendentes.Count == 0) return;

        var email = sp.GetService<IEnviadorDeEmail>();
        if (email is null || !email.Configurado)
        {
            var motivo = email?.MotivoDeNaoConfigurado ?? "Nenhum provedor de e-mail registrado.";
            foreach (var m in pendentes)
                await SuprimirAsync(db, m.Id, $"E-mail não enviado: {motivo}", ct);

            _log.LogWarning("{Qtd} e-mail(s) suprimido(s) no tenant {TenantId}: {Motivo}", pendentes.Count, tenantId, motivo);
            return;
        }

        foreach (var mensagem in pendentes)
        {
            ct.ThrowIfCancellationRequested();
            if (!await ReservarAsync(db, mensagem.Id, ct)) continue;

            await db.Entry(mensagem).ReloadAsync(ct);
            Marcar(mensagem, await EnviarEmailAsync(email, mensagem, ct));
            await db.SaveChangesAsync(ct);
            RegistrarEnvio(tenantId, email.Provedor);
        }
    }

    /// <summary>
    /// Manda uma linha pelo <see cref="IEnviadorDeEmail"/> e traduz o resultado para o
    /// <see cref="SendResult"/> que o <see cref="Marcar"/> já sabe aplicar (tentativas, retry,
    /// <c>LastError</c>) — um caminho só para contar envio, não dois.
    /// </summary>
    private static async Task<SendResult> EnviarEmailAsync(IEnviadorDeEmail email, OutboxMessage mensagem, CancellationToken ct)
    {
        try
        {
            var r = await email.EnviarAsync(mensagem.Destination, AssuntoDe(mensagem), HtmlDe(mensagem.Body), mensagem.Body, ct);
            return r.Enviado
                ? SendResult.Sucesso(r.IdNoProvedor, r.StatusCode ?? 200)
                // Retentável: quase toda falha de SES é rede ou limite. Credencial errada também
                // volta aqui, e aí as 3 tentativas do retry acabam e a linha morre em Failed — que
                // é o que a Fila precisa mostrar.
                : SendResult.Falha(r.StatusCode, r.Erro ?? "O provedor recusou o e-mail.", retryable: true);
        }
        catch (Exception ex)
        {
            return SendResult.Falha(null, ex.Message, retryable: true);
        }
    }

    /// <summary>
    /// O assunto: o rótulo do evento, que é o mesmo texto da tela de Mensagens. A linha do outbox
    /// não tem campo de assunto — e não precisa ganhar um só para isto, porque o rótulo do catálogo
    /// é exatamente a frase curta que descreve o aviso ("Integração fora do ar").
    /// </summary>
    public static string AssuntoDe(OutboxMessage mensagem) =>
        MessagingSeedDefaults.Buscar(mensagem.EventKey)?.Rotulo is { Length: > 0 } rotulo
            ? rotulo
            : "Aviso do Maré Auto";

    /// <summary>
    /// O corpo em HTML a partir do texto puro: escapado e com as quebras de linha preservadas.
    ///
    /// Escapar não é zelo teórico — o corpo carrega nome de cliente e motivo de erro do provedor,
    /// e um <c>&lt;</c> cru quebraria a mensagem no cliente de e-mail.
    /// </summary>
    public static string HtmlDe(string texto)
    {
        var escapado = texto
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("\n", "<br>", StringComparison.Ordinal);

        return $"<p style=\"font:15px/1.5 system-ui,sans-serif;color:#1a1a1a\">{escapado}</p>";
    }

    // ───────────────────────── reserva (lock) ─────────────────────────

    /// <summary>
    /// O mínimo para ROTEAR a linha antes de reservá-la: o roteador precisa saber a audiência
    /// (destino + cliente), o evento e se os parâmetros do template estão gravados. A entidade
    /// inteira só é carregada depois da reserva, como antes.
    /// </summary>
    private sealed record Candidato(Guid Id, string Destination, Guid? CustomerId, string EventKey, string? TemplateParamsJson);

    private static Task<List<Candidato>> CandidatosAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var agora = DateTime.UtcNow;
        return db.OutboxMessages.IgnoreQueryFilters()
            .Where(m => m.TenantId == tenantId
                        && (m.Status == OutboxStatus.Pending || m.Status == OutboxStatus.Retry)
                        && m.ScheduledFor <= agora
                        && (m.NextAttemptAt == null || m.NextAttemptAt <= agora)
                        && m.Channel != OutboxChannel.Email)
            .OrderBy(m => m.ScheduledFor)
            .Take(TamanhoDoLote)
            .Select(m => new Candidato(m.Id, m.Destination, m.CustomerId, m.EventKey, m.TemplateParamsJson))
            .ToListAsync(ct);
    }

    /// <summary>
    /// Suprime a linha que nenhum provedor atende, com UM update condicional (como a reserva), e
    /// SEM gastar tentativa: não houve tentativa, houve decisão. O motivo vai em <c>LastError</c>,
    /// que é o que a Fila mostra.
    ///
    /// <para>
    /// O motivo vai como <see cref="SuppressedReason.Cancelled"/> por falta de slot melhor no enum
    /// (<c>SuppressedReason</c> nasceu para consentimento, dedupe e teto; "canal sem provedor" não
    /// existe lá). Quem for acrescentar o valor novo mexe no Domain e na migration — a frase em
    /// <c>LastError</c> já diz a verdade inteira.
    /// </para>
    /// </summary>
    public static async Task<bool> SuprimirAsync(AppDbContext db, Guid id, string motivo, CancellationToken ct)
    {
        var afetadas = await db.OutboxMessages.IgnoreQueryFilters()
            .Where(m => m.Id == id && (m.Status == OutboxStatus.Pending || m.Status == OutboxStatus.Retry))
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.Status, OutboxStatus.Suppressed)
                .SetProperty(m => m.SuppressedReason, SuppressedReason.Cancelled)
                .SetProperty(m => m.LastError, Corta(motivo, 400))
                .SetProperty(m => m.UpdatedAt, DateTime.UtcNow), ct);

        if (afetadas == 0) return false;

        var rastreada = db.ChangeTracker.Entries<OutboxMessage>().FirstOrDefault(e => e.Entity.Id == id);
        if (rastreada is not null) await rastreada.ReloadAsync(ct);
        return true;
    }

    /// <summary>
    /// Reserva a linha com UM update condicional: <c>Pending|Retry → Sending</c> e <c>Attempts+1</c>.
    /// Duas instâncias podem listar a mesma linha, mas só uma vê <c>1</c> linha afetada — é o
    /// equivalente portável do <c>FOR UPDATE SKIP LOCKED</c>.
    /// </summary>
    public static async Task<bool> ReservarAsync(AppDbContext db, Guid id, CancellationToken ct)
    {
        var afetadas = await db.OutboxMessages.IgnoreQueryFilters()
            .Where(m => m.Id == id && (m.Status == OutboxStatus.Pending || m.Status == OutboxStatus.Retry))
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.Status, OutboxStatus.Sending)
                .SetProperty(m => m.Attempts, m => m.Attempts + 1), ct);

        if (afetadas == 0) return false;

        // A linha pode estar no change tracker com o estado antigo: recarrega para o worker ver Sending.
        var rastreada = db.ChangeTracker.Entries<OutboxMessage>().FirstOrDefault(e => e.Entity.Id == id);
        if (rastreada is not null) await rastreada.ReloadAsync(ct);
        return true;
    }

    // ───────────────────────── envio ─────────────────────────

    private async Task EnviarAsync(AppDbContext db, IUnitOfWork uow, IMessagingLookup lookup,
        RoteadorDeWhatsApp roteador, RoteadorDeWhatsApp.Rota rota, OutboxMessage mensagem, CancellationToken ct)
    {
        var sender = rota.Enviador!;

        // Opt-out reconferido no momento do envio (MSG-06): o cliente pode ter pedido para sair
        // DEPOIS de a mensagem entrar na fila.
        if (mensagem.CustomerId is Guid customerId)
        {
            var cliente = await lookup.ClienteAsync(mensagem.TenantId, customerId, ct);
            // Mesma regra do despachante e do cartão do Radar (`ConsentimentoDeWhatsApp`). O
            // telefone conferido é o DESTINO da linha, que é o número que sairia daqui — não o
            // cadastro, que pode ter mudado de número desde o enfileiramento.
            var proibido = cliente is not null && !cliente.PodeReceber(mensagem.IsMarketing, mensagem.Destination);
            if (proibido)
            {
                mensagem.Status = OutboxStatus.Suppressed;
                mensagem.SuppressedReason = SuppressedReason.OptOut;
                mensagem.LastError = "O cliente pediu para não receber mensagens.";
                await db.SaveChangesAsync(ct);
                return;
            }
        }

        SendResult resultado;
        try
        {
            resultado = rota.PorTemplate
                ? await sender.SendTemplateAsync(mensagem.TenantId, mensagem.Destination, PedidoDe(rota, mensagem), ct)
                : mensagem.Channel == OutboxChannel.WhatsAppMedia && mensagem.MediaUrl is { Length: > 0 }
                    ? await sender.SendMediaAsync(mensagem.TenantId, mensagem.Destination, Midia(mensagem)!, ct)
                    : await sender.SendTextAsync(mensagem.TenantId, mensagem.Destination, mensagem.Body, ct);
        }
        catch (Exception ex)
        {
            resultado = SendResult.Falha(null, ex.Message, retryable: true);
        }

        // ── PLANO B: a Meta recusou o TEMPLATE, mas o texto ainda pode sair ──
        //
        // Visto em 13/12/2026, na OS #96: o aviso "Veículo recebido" morreu com
        // `(#132001) Template name does not exist in the translation`. Não era nome errado nem
        // catálogo desalinhado — conferido um a um, os 28 do código existem na conta e 27 estão
        // APPROVED. `koryumm_service_order_checked_in` estava PENDING, esperando a revisão da Meta.
        //
        // Um template na fila de aprovação não pode custar o aviso do cliente. O roteador já
        // desviava para a sessão ANTES de enviar — evento sem template, template sem parâmetro —
        // e era incoerente a mesma mensagem morrer quando a recusa vem depois, da própria Meta.
        //
        // Só para a família do TEMPLATE. Número inválido, janela de 24 h, conta bloqueada: nada
        // disso melhora trocando de provedor, e tentar de novo por outro caminho seria insistir
        // onde a resposta foi não.
        //
        // O corpo já vai renderizado na linha (`Body`) desde o despacho, justamente para isto.
        if (!resultado.Ok && resultado.ProblemaDeTemplate && roteador.EnviadorDeSessao() is { } sessao)
        {
            var recusa = resultado.Error;
            try
            {
                var pelaSessao = mensagem.Channel == OutboxChannel.WhatsAppMedia && mensagem.MediaUrl is { Length: > 0 }
                    ? await sessao.SendMediaAsync(mensagem.TenantId, mensagem.Destination, Midia(mensagem)!, ct)
                    : await sessao.SendTextAsync(mensagem.TenantId, mensagem.Destination, mensagem.Body, ct);

                if (pelaSessao.Ok)
                {
                    _log.LogWarning(
                        "Template {Template} recusado pela Meta ({Recusa}): a mensagem {Id} saiu pela sessão.",
                        rota.NomeDoTemplate, recusa, mensagem.Id);
                    Marcar(mensagem, pelaSessao);
                    // O motivo fica gravado mesmo com a linha ENVIADA: sem isto, um template parado
                    // em aprovação há semanas não aparece em lugar nenhum — tudo "enviado", e
                    // ninguém descobre que o canal oficial está fora do ar.
                    mensagem.LastError = $"Pela sessão: a Meta recusou o template. {recusa}";
                    await db.SaveChangesAsync(ct);
                    RegistrarEnvio(mensagem.TenantId, sessao.Provedor);
                    return;
                }

                // A sessão também não deu: fica a recusa da META no registro, que é a causa raiz.
                _log.LogWarning(
                    "Template {Template} recusado pela Meta e a sessão também falhou: {Erro}",
                    rota.NomeDoTemplate, pelaSessao.Error);
            }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "Plano B pela sessão falhou para a mensagem {Id}.", mensagem.Id);
            }
        }

        Marcar(mensagem, resultado);

        if (mensagem.Status == OutboxStatus.Failed)
        {
            var falhas = await db.OutboxMessages.IgnoreQueryFilters()
                .CountAsync(m => m.TenantId == mensagem.TenantId
                                 && m.Status == OutboxStatus.Failed
                                 && m.UpdatedAt >= DateTime.UtcNow.AddMinutes(-30), ct);
            db.AddEvent(new IntegrationSendFailedEvent(mensagem.TenantId, mensagem.Id, falhas + 1,
                mensagem.LastError, null));
        }

        // CommitAsync: salva a linha e despacha o evento de falha na MESMA transação.
        await uow.CommitAsync(ct);
        RegistrarEnvio(mensagem.TenantId, sender.Provedor);
    }

    /// <summary>
    /// O pedido de template: nome aprovado (escolhido pelo <c>eventKey</c>), os parâmetros na ordem
    /// em que o despachante os gravou, o corpo já renderizado — que é o que um provedor de texto
    /// livre envia e o que a tela de Mensagens mostra — e a mídia do cabeçalho quando a linha tem.
    ///
    /// <para>
    /// <c>ParametroDoBotao</c> vem de <c>OutboxMessage.TemplateButtonParam</c>, gravado pelo
    /// despachante. Já foi nulo aqui, e isso derrubava os templates com botão de URL: sem o
    /// sufixo, <c>MetaWhatsAppSender.Impedimento</c> recusa a mensagem antes de sair da máquina e a
    /// linha morre em <c>Failed</c> ("tem botão de link e o token do endereço não veio"). Linha
    /// antiga, enfileirada antes da coluna existir, continua vindo nula — e continua sendo recusada,
    /// que é o certo: o template exige o botão.
    /// </para>
    /// </summary>
    private static PedidoDeTemplate PedidoDe(RoteadorDeWhatsApp.Rota rota, OutboxMessage mensagem) =>
        new(rota.NomeDoTemplate!,
            TemplatesDaMeta.Idioma,
            ParametrosDaMeta.Ler(mensagem.TemplateParamsJson),
            mensagem.Body,
            Midia(mensagem),
            mensagem.TemplateButtonParam);

    private static MediaMessage? Midia(OutboxMessage m) =>
        m.Channel == OutboxChannel.WhatsAppMedia && m.MediaUrl is { Length: > 0 } url
            ? new MediaMessage(url, m.MediaType ?? "image", m.Body, m.MediaName)
            : null;

    /// <summary>Aplica o resultado (NOTIFICACOES §7-e). Público para o teste de retry.</summary>
    public static void Marcar(OutboxMessage mensagem, SendResult resultado)
    {
        var agora = DateTime.UtcNow;

        if (resultado.Ok)
        {
            mensagem.Status = OutboxStatus.Sent;
            mensagem.SentAt = agora;
            mensagem.ProviderMessageId = Corta(resultado.ProviderMessageId, 120);
            mensagem.NextAttemptAt = null;
            mensagem.LastError = null;
            return;
        }

        mensagem.LastError = Corta(resultado.Error ?? $"HTTP {resultado.StatusCode}", 400);

        // 4xx que não é 429: não repete. Número inválido não melhora na terceira tentativa.
        if (!resultado.Retryable)
        {
            mensagem.Status = OutboxStatus.Failed;
            mensagem.NextAttemptAt = null;
            return;
        }

        var tentativa = mensagem.Attempts; // já foi incrementado na reserva
        if (tentativa >= OutboxMessage.MaxTentativas)
        {
            mensagem.Status = OutboxStatus.Failed;
            mensagem.NextAttemptAt = null;
            return;
        }

        mensagem.Status = OutboxStatus.Retry;
        var indice = Math.Clamp(tentativa - 1, 0, OutboxMessage.AtrasosDeRetry.Length - 1);
        mensagem.NextAttemptAt = agora + OutboxMessage.AtrasosDeRetry[indice];
    }

    // ───────────────────────── estado do provedor ─────────────────────────
    //
    // Aqui não se pergunta "a sessão está de pé" nem "há canal para o cliente": pergunta-se ao
    // provedor QUE O ROTEADOR JÁ ESCOLHEU para aquela linha, e o cache é por (tenant, provedor).
    // É o uso certo de `IWhatsAppSender` — um por rota, nunca "o" provedor injetado sozinho.

    private async Task<WhatsAppStatus> StatusAsync(IWhatsAppSender sender, Guid tenantId, CancellationToken ct)
    {
        var chave = (tenantId, sender.Provedor);
        if (_status.TryGetValue(chave, out var cache) && DateTime.UtcNow - cache.Em < CacheDeStatus)
            return cache.Status;

        WhatsAppStatus status;
        try { status = await sender.GetStatusAsync(tenantId, ct); }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Não deu para consultar o status do WhatsApp ({Provedor}) do tenant {TenantId}.",
                sender.Provedor, tenantId);
            status = new WhatsAppStatus(true, "unknown", null, ex.Message);
        }

        _status[chave] = (status, DateTime.UtcNow);
        return status;
    }

    /// <summary>
    /// Provedor fora: as linhas FICAM <c>Pending</c> (ninguém perde mensagem e nenhuma tentativa é
    /// gasta). Passados 30 min, avisa o dono uma vez por provedor — e o relógio recomeça, para o
    /// aviso não repetir a cada linha do lote.
    /// </summary>
    private async Task TratarProvedorForaAsync(AppDbContext db, IUnitOfWork uow, Guid tenantId,
        IWhatsAppSender sender, WhatsAppStatus status, CancellationToken ct)
    {
        var chave = (tenantId, sender.Provedor);
        var desde = _foraDesde.GetOrAdd(chave, DateTime.UtcNow);
        if (DateTime.UtcNow - desde < ToleranciaDeSessaoFora) return;
        _foraDesde[chave] = DateTime.UtcNow;

        var pendentes = await db.OutboxMessages.IgnoreQueryFilters()
            .CountAsync(m => m.TenantId == tenantId && m.Status == OutboxStatus.Pending, ct);

        db.AddEvent(new GenericDomainEvent("integration.session_down", tenantId, "IntegrationSetting", Guid.Empty,
            new Dictionary<string, object?>
            {
                ["integracao.nome"] = $"WhatsApp ({sender.Provedor})",
                ["integracao.erro"] = status.Configured ? status.State : "não configurado",
                ["fila.pendentes"] = pendentes,
                [DomainEventKeys.Link] = "/integracoes",
            }));

        await uow.CommitAsync(ct);
    }

    // ───────────────────────── ritmo ─────────────────────────

    /// <summary>Espera até caber no teto de 20 envios por minuto (a fila espera, não descarta).</summary>
    private async Task AguardarVagaAsync(Guid tenantId, string provedor, CancellationToken ct)
    {
        var fila = _envios.GetOrAdd((tenantId, provedor), _ => new Queue<DateTime>());
        lock (fila)
        {
            var limite = DateTime.UtcNow.AddMinutes(-1);
            while (fila.Count > 0 && fila.Peek() < limite) fila.Dequeue();
        }

        DateTime? esperarAte = null;
        lock (fila)
        {
            if (fila.Count >= MaxPorMinuto) esperarAte = fila.Peek().AddMinutes(1);
        }

        if (esperarAte is DateTime quando)
        {
            var espera = quando - DateTime.UtcNow;
            if (espera > TimeSpan.Zero) await Task.Delay(espera, ct);
        }
    }

    private void RegistrarEnvio(Guid tenantId, string provedor)
    {
        var fila = _envios.GetOrAdd((tenantId, provedor), _ => new Queue<DateTime>());
        lock (fila) fila.Enqueue(DateTime.UtcNow);
    }

    private Task PausarAsync(CancellationToken ct)
    {
        var ms = _aleatorio.Next((int)PausaMinima.TotalMilliseconds, (int)PausaMaxima.TotalMilliseconds + 1);
        return Task.Delay(ms, ct);
    }

    private static string? Corta(string? v, int max) =>
        v is null ? null : v.Length <= max ? v : v[..max];
}
