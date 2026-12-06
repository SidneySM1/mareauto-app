using System.Collections.Concurrent;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Workers;

/// <summary>
/// O ÚNICO lugar que envia WhatsApp (MSG-06; NOTIFICACOES §7). Tick de 15 s; por tenant: pesca até 50
/// linhas <c>Pending</c>/<c>Retry</c> com <c>ScheduledFor &lt;= agora</c>, reserva cada uma
/// (<c>Sending</c> + <c>Attempts+1</c>, uma por instância), confere a sessão, reconfere o opt-out,
/// envia pelo <see cref="IWhatsAppSender"/> com pausa de 2–4 s e teto de 20/min — isso reduz o risco
/// de o número ser bloqueado, que é o maior risco operacional do produto.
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

    /// <summary>Status da sessão em cache por tenant (não consultar a uazapi 50 vezes por lote).</summary>
    private readonly ConcurrentDictionary<Guid, (WhatsAppStatus Status, DateTime Em)> _status = new();

    /// <summary>Desde quando a sessão deste tenant está fora — base da tolerância de 30 min.</summary>
    private readonly ConcurrentDictionary<Guid, DateTime> _foraDesde = new();

    /// <summary>Horário dos últimos envios por tenant, para o teto de 20/min.</summary>
    private readonly ConcurrentDictionary<Guid, Queue<DateTime>> _envios = new();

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
                            && (m.NextAttemptAt == null || m.NextAttemptAt <= agora)
                            && m.Channel != OutboxChannel.Email)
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
        var sender = sp.GetService<IWhatsAppSender>();
        var uow = sp.GetRequiredService<IUnitOfWork>();
        var lookup = sp.GetRequiredService<IMessagingLookup>();

        if (sender is null)
        {
            _log.LogDebug("Nenhum IWhatsAppSender registrado (módulo integracoes ausente): fila do tenant {TenantId} intacta.", tenantId);
            return;
        }

        var status = await StatusAsync(sender, tenantId, ct);
        if (!status.Connected)
        {
            await TratarSessaoForaAsync(db, uow, tenantId, status, ct);
            return;
        }
        _foraDesde.TryRemove(tenantId, out _);

        var ids = await CandidatosAsync(db, tenantId, ct);
        foreach (var id in ids)
        {
            ct.ThrowIfCancellationRequested();
            if (!await ReservarAsync(db, id, ct)) continue; // outra instância pegou esta linha

            var mensagem = await db.OutboxMessages.IgnoreQueryFilters().FirstOrDefaultAsync(m => m.Id == id, ct);
            if (mensagem is null) continue;

            await AguardarVagaAsync(tenantId, ct);
            await EnviarAsync(db, uow, lookup, sender, mensagem, ct);
            await PausarAsync(ct);
        }
    }

    // ───────────────────────── reserva (lock) ─────────────────────────

    private static Task<List<Guid>> CandidatosAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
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
            .Select(m => m.Id)
            .ToListAsync(ct);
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

    private async Task EnviarAsync(AppDbContext db, IUnitOfWork uow, IMessagingLookup lookup, IWhatsAppSender sender,
        OutboxMessage mensagem, CancellationToken ct)
    {
        // Opt-out reconferido no momento do envio (MSG-06): o cliente pode ter pedido para sair
        // DEPOIS de a mensagem entrar na fila.
        if (mensagem.CustomerId is Guid customerId)
        {
            var cliente = await lookup.ClienteAsync(mensagem.TenantId, customerId, ct);
            var proibido = cliente is not null && (
                !cliente.TemWhatsApp
                || (mensagem.IsMarketing && !cliente.MarketingPermitido)
                || (!mensagem.IsMarketing && !cliente.TransacionalPermitido));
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
            resultado = mensagem.Channel == OutboxChannel.WhatsAppMedia && mensagem.MediaUrl is { Length: > 0 }
                ? await sender.SendMediaAsync(mensagem.TenantId, mensagem.Destination,
                    new MediaMessage(mensagem.MediaUrl, mensagem.MediaType ?? "image", mensagem.Body, mensagem.MediaName), ct)
                : await sender.SendTextAsync(mensagem.TenantId, mensagem.Destination, mensagem.Body, ct);
        }
        catch (Exception ex)
        {
            resultado = SendResult.Falha(null, ex.Message, retryable: true);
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
        RegistrarEnvio(mensagem.TenantId);
    }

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

    // ───────────────────────── sessão ─────────────────────────

    private async Task<WhatsAppStatus> StatusAsync(IWhatsAppSender sender, Guid tenantId, CancellationToken ct)
    {
        if (_status.TryGetValue(tenantId, out var cache) && DateTime.UtcNow - cache.Em < CacheDeStatus)
            return cache.Status;

        WhatsAppStatus status;
        try { status = await sender.GetStatusAsync(tenantId, ct); }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Não deu para consultar o status do WhatsApp do tenant {TenantId}.", tenantId);
            status = new WhatsAppStatus(true, "unknown", null, ex.Message);
        }

        _status[tenantId] = (status, DateTime.UtcNow);
        return status;
    }

    /// <summary>
    /// Sessão fora: as linhas FICAM <c>Pending</c> (ninguém perde mensagem e nenhuma tentativa é
    /// gasta). Passados 30 min, avisa o dono uma vez (o dedupe de 6 h da regra segura o resto).
    /// </summary>
    private async Task TratarSessaoForaAsync(AppDbContext db, IUnitOfWork uow, Guid tenantId, WhatsAppStatus status, CancellationToken ct)
    {
        var desde = _foraDesde.GetOrAdd(tenantId, DateTime.UtcNow);
        if (DateTime.UtcNow - desde < ToleranciaDeSessaoFora) return;

        var pendentes = await db.OutboxMessages.IgnoreQueryFilters()
            .CountAsync(m => m.TenantId == tenantId && m.Status == OutboxStatus.Pending, ct);

        db.AddEvent(new GenericDomainEvent("integration.session_down", tenantId, "IntegrationSetting", Guid.Empty,
            new Dictionary<string, object?>
            {
                ["integracao.nome"] = "WhatsApp (uazapi)",
                ["integracao.erro"] = status.Configured ? status.State : "não configurado",
                ["fila.pendentes"] = pendentes,
                [DomainEventKeys.Link] = "/integracoes",
            }));

        await uow.CommitAsync(ct);
    }

    // ───────────────────────── ritmo ─────────────────────────

    /// <summary>Espera até caber no teto de 20 envios por minuto (a fila espera, não descarta).</summary>
    private async Task AguardarVagaAsync(Guid tenantId, CancellationToken ct)
    {
        var fila = _envios.GetOrAdd(tenantId, _ => new Queue<DateTime>());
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

    private void RegistrarEnvio(Guid tenantId)
    {
        var fila = _envios.GetOrAdd(tenantId, _ => new Queue<DateTime>());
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
